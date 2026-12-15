using System;
using System.Collections.Generic;
using UnityEngine;

namespace AT_Murayama.CourseGuideUI
{
    /// <summary>
    /// コースの分岐地点・橋の下などの任意スプライン地点で、矢印以外のスタイリッシュな進路ガイドUIを表示する統括コントローラー。
    /// ・他メンバーのコードや共有シーンを一切変更せず、CourseNetwork / CourseSpline / RaceManager / PlayerManager を外部読み取り専用で監視する。
    /// ・複数ビジュアルパターンの即時切替＋将来の新パターン追加（CustomShader / ICourseGuideVisual）に対応。
    /// ・Update/LateUpdate 内 0 GC Alloc を厳守。
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class CourseGuideUIController : MonoBehaviour
    {
        [Header("ビジュアルパターン（即時切替＆将来拡張）")]
        [SerializeField] private CourseGuidePatternType _patternType = CourseGuidePatternType.VisorArc;

        [Tooltip("PatternType が CustomShader のときに使用する独自シェーダー（CourseGuideCommon.cginc 準拠）")]
        [SerializeField] private Shader _customShader;

        [Tooltip("CustomShader 使用時の配置領域（固定ボックス or 画面四辺オーバーレイ）")]
        [SerializeField] private CourseGuidePatternLayout _customShaderLayout = CourseGuidePatternLayout.AnchoredBox;

        [Tooltip("PatternType が CustomVisual のときに使用する ICourseGuideVisual 実装コンポーネント")]
        [SerializeField] private MonoBehaviour _customVisualComponent;

        [Header("画面配置・サイズ調整（人間による後調整前提）")]
        [Tooltip("Canvas の描画順。PauseMenu(200) やカメラ警告(1000) より奥にする")]
        [SerializeField] private int _canvasSortingOrder = 50;

        [Tooltip("固定位置の基準アンカー。CustomFreeRect にすると Canvas 上の GuideIconAnchor を手動ドラッグ調整できる")]
        [SerializeField] private CourseGuideScreenAnchor _screenAnchor = CourseGuideScreenAnchor.TopCenter;

        [Tooltip("基準アンカーからのオフセット（1920x1080基準 px）")]
        [SerializeField] private Vector2 _anchoredOffset = new Vector2(0f, -210f);

        [Tooltip("固定配置ボックスの大きさ（1920x1080基準 px）")]
        [SerializeField] private Vector2 _iconSize = new Vector2(360f, 360f);

        [Tooltip("全体スケール倍率")]
        [Range(0.25f, 2.5f)]
        [SerializeField] private float _uniformScale = 1f;

        [Header("カラー・アニメーション表現")]
        [SerializeField] private Color _primaryColor = new Color(0.25f, 0.92f, 1.0f, 1.0f);
        [SerializeField] private Color _secondaryColor = new Color(0.55f, 0.95f, 1.0f, 0.78f);
        [SerializeField] private Color _warningColor = new Color(1.0f, 0.56f, 0.14f, 1.0f);

        [Range(0f, 2.5f)]
        [SerializeField] private float _glowStrength = 1.0f;

        [Range(0.2f, 3.0f)]
        [SerializeField] private float _animationSpeed = 1.0f;

        [Range(0.5f, 2.0f)]
        [SerializeField] private float _lineThicknessScale = 1.0f;

        [Tooltip("EdgeSweep（周辺視野光スイープ）用の発光帯の太さ（画面比）")]
        [Range(0.02f, 0.25f)]
        [SerializeField] private float _edgeSweepThickness = 0.085f;

        [Tooltip("EdgeSweep 用の画面端からの内側余白（画面比）")]
        [Range(0f, 0.15f)]
        [SerializeField] private float _edgeSweepMargin = 0.015f;

        [Min(0f)]
        [SerializeField] private float _fadeInDuration = 0.18f;

        [Min(0f)]
        [SerializeField] private float _fadeOutDuration = 0.22f;

        [Header("コース・レース参照（未設定時はシーン自動検索）")]
        [SerializeField] private RaceManager _raceManager;
        [SerializeField] private PlayerManager _playerManager;
        [SerializeField] private CourseNetwork _courseNetwork;
        [SerializeField] private CourseSpline _courseSpline;

        [Tooltip("RaceManager や PlayerManager が無い検証シーン用の追跡ターゲット（任意）")]
        [SerializeField] private Transform _fallbackPlayerTarget;

        [Tooltip("ONのとき、カウントダウン終了(GO)前とプレイヤーのゴール後は非表示にする")]
        [SerializeField] private bool _hideOutsideRacing = true;

        [Tooltip("ONのとき、ポーズ復帰カウントダウン中は表示を維持する")]
        [SerializeField] private bool _keepVisibleDuringResumeCountdown = true;

        [Header("分岐の自動検出設定")]
        [Tooltip("ONなら CourseNetwork.Branches から分岐地点と方向を自動検出する")]
        [SerializeField] private bool _autoDetectBranches = true;

        [Tooltip("自動検出した分岐の既定の案内方式（既定は片側・分岐側。両対応可）")]
        [SerializeField] private CourseGuideBranchGuidanceMode _defaultBranchGuidanceMode = CourseGuideBranchGuidanceMode.BranchSideOnly;

        [Tooltip("この距離（m）以内に並んだ複数分岐を1つの分岐イベントとしてまとめる")]
        [Min(0f)]
        [SerializeField] private float _branchGroupTolerance = 15f;

        [Tooltip("分岐方向の自動算出に使う先読み距離のフォールバック（m）")]
        [Min(5f)]
        [SerializeField] private float _branchDirectionProbeDistance = 25f;

        [Tooltip("分岐点通過後に案内を維持する最小余韻距離（m。ForkZoneEndOnMain と大きい方を採用）")]
        [Min(0f)]
        [SerializeField] private float _branchExitAfterDistance = 10f;

        [Tooltip("ONなら自動算出された分岐方向が上下左右に近いとき、4方向へ綺麗にスナップする")]
        [SerializeField] private bool _snapNearCardinalDirections = true;

        [Range(0f, 44f)]
        [SerializeField] private float _cardinalSnapThresholdDegrees = 25f;

        [Tooltip("特定の CourseBranch だけ案内方式・方向・距離・色を個別上書きするリスト")]
        [SerializeField] private List<BranchGuideOverride> _branchOverrides = new List<BranchGuideOverride>();

        [Header("表示タイミング設定（自動分岐・手動地点の共通既定）")]
        [SerializeField] private CourseGuideTriggerTimingMode _timingMode = CourseGuideTriggerTimingMode.TimeToArrival;

        [Min(5f)]
        [SerializeField] private float _defaultLeadInDistance = 150f;

        [Min(0.2f)]
        [SerializeField] private float _defaultLeadInSeconds = 2.6f;

        [Min(5f)]
        [SerializeField] private float _minTimeBasedLeadDistance = 60f;

        [Min(10f)]
        [SerializeField] private float _maxTimeBasedLeadDistance = 260f;

        [Header("視界反転（ViewFlip 妨害弾）時の挙動")]
        [SerializeField] private CourseGuideViewFlipBehavior _viewFlipBehavior = CourseGuideViewFlipBehavior.KeepPhysicalInput;

        [Header("手動スプライン地点リスト（橋の下・任意カーブ等）")]
        [SerializeField] private List<ManualGuidePoint> _manualPoints = new List<ManualGuidePoint>();

        [Tooltip("ONのとき、このオブジェクトが未選択でも Scene ビュー上に手動地点のギズモを表示する")]
        [SerializeField] private bool _alwaysShowSceneGizmos = true;

        [Header("ビュー参照（自動構築）")]
        [SerializeField] private CourseGuideVisualView _visualView;

        [Header("エディタ／テスト用 ライブプレビュー")]
        [SerializeField] private bool _previewEnabled = false;
        [SerializeField] private CourseGuideDisplayMode _previewDisplayMode = CourseGuideDisplayMode.SingleDirection;
        [SerializeField] private CourseGuideDirection _previewDirection = CourseGuideDirection.Right;
        [SerializeField] private float _previewCustomAngleDeg = 0f;
        [SerializeField] private CourseGuideDirection _previewSecondaryDirection = CourseGuideDirection.Left;
        [SerializeField] private CourseGuideContextKind _previewContextKind = CourseGuideContextKind.Branch;
        [SerializeField] private CourseGuideHighlightSide _previewHighlightSide = CourseGuideHighlightSide.None;
        [Range(0f, 1f)]
        [SerializeField] private float _previewProximity = 0.65f;
        [SerializeField] private EViewFlip _previewViewFlip = EViewFlip.None;
        [SerializeField] private bool _previewAnimateInEditMode = true;

        // 実行時状態（スクリプト再コンパイル時の残留防止のためすべて NonSerialized）
        [NonSerialized] private CourseGuideEvaluator _evaluator;
        [NonSerialized] private ICourseRoute _subscribedRoute;
        [NonSerialized] private ICourseGuideVisual _cachedCustomVisual;
        [NonSerialized] private MonoBehaviour _cachedCustomVisualSource;
        [NonSerialized] private float _currentVisibility;
        [NonSerialized] private CourseGuideSignal _lastRenderedSignal;
        [NonSerialized] private bool _hasCommittedCurrentFork;
        [NonSerialized] private float _lastCommittedForkDistance;
        [NonSerialized] private float _lastMainDistance;
        [NonSerialized] private string _lastActiveSourceSummary;
        [NonSerialized] private bool _referencesResolved;
        [NonSerialized] private float _previewElapsed;
        [NonSerialized] private double _lastEditModeTimestamp;

        public CourseGuidePatternType PatternType
        {
            get => _patternType;
            set => _patternType = value;
        }

        public CourseGuideScreenAnchor ScreenAnchor
        {
            get => _screenAnchor;
            set => _screenAnchor = value;
        }

        public Vector2 AnchoredOffset
        {
            get => _anchoredOffset;
            set => _anchoredOffset = value;
        }

        public Vector2 IconSize
        {
            get => _iconSize;
            set => _iconSize = value;
        }

        public float UniformScale
        {
            get => _uniformScale;
            set => _uniformScale = value;
        }

        public CourseGuideViewFlipBehavior ViewFlipBehavior
        {
            get => _viewFlipBehavior;
            set => _viewFlipBehavior = value;
        }

        public Color PrimaryColor
        {
            get => _primaryColor;
            set => _primaryColor = value;
        }

        public static void GetColorPreset(
            CourseGuideColorPreset preset,
            out Color primary,
            out Color secondary,
            out Color warning)
        {
            switch (preset)
            {
                case CourseGuideColorPreset.WarningYellow:
                    primary = new Color(1.0f, 0.84f, 0.10f, 1.0f);
                    secondary = new Color(1.0f, 0.72f, 0.25f, 0.78f);
                    warning = new Color(1.0f, 0.32f, 0.12f, 1.0f);
                    return;

                case CourseGuideColorPreset.WarningAmber:
                    primary = new Color(1.0f, 0.52f, 0.08f, 1.0f);
                    secondary = new Color(1.0f, 0.70f, 0.28f, 0.78f);
                    warning = new Color(1.0f, 0.20f, 0.16f, 1.0f);
                    return;

                case CourseGuideColorPreset.AlertRed:
                    primary = new Color(1.0f, 0.20f, 0.18f, 1.0f);
                    secondary = new Color(1.0f, 0.48f, 0.35f, 0.78f);
                    warning = new Color(1.0f, 0.76f, 0.12f, 1.0f);
                    return;

                case CourseGuideColorPreset.NeonGreen:
                    primary = new Color(0.20f, 0.96f, 0.55f, 1.0f);
                    secondary = new Color(0.52f, 1.0f, 0.78f, 0.78f);
                    warning = new Color(1.0f, 0.56f, 0.14f, 1.0f);
                    return;

                default:
                    primary = new Color(0.25f, 0.92f, 1.0f, 1.0f);
                    secondary = new Color(0.55f, 0.95f, 1.0f, 0.78f);
                    warning = new Color(1.0f, 0.56f, 0.14f, 1.0f);
                    return;
            }
        }

        public void ApplyColorPreset(CourseGuideColorPreset preset, bool syncSecondaryAndWarning = true)
        {
            GetColorPreset(preset, out Color primary, out Color secondary, out Color warning);
            _primaryColor = primary;
            if (syncSecondaryAndWarning)
            {
                _secondaryColor = secondary;
                _warningColor = warning;
            }
        }

        public CourseGuideVisualView VisualView => _visualView;
        public CourseNetwork CourseNetwork => _courseNetwork;
        public CourseSpline MainSpline => _courseSpline != null ? _courseSpline : (_courseNetwork != null ? _courseNetwork.MainSpline : null);
        public List<ManualGuidePoint> ManualPoints => _manualPoints;
        public List<BranchGuideOverride> BranchOverrides => _branchOverrides;
        public bool AlwaysShowSceneGizmos => _alwaysShowSceneGizmos;
        public float DefaultLeadInDistance => _defaultLeadInDistance;
        public bool PreviewEnabled => _previewEnabled;
        public bool PreviewAnimateInEditMode => _previewAnimateInEditMode;
        public CourseGuideSignal LastRenderedSignal => _lastRenderedSignal;
        public string LastActiveSourceSummary => _lastActiveSourceSummary;

        private void OnEnable()
        {
            _evaluator = new CourseGuideEvaluator();
            _referencesResolved = false;
            _currentVisibility = 0f;
            _hasCommittedCurrentFork = false;
            _lastCommittedForkDistance = -9999f;
            _lastMainDistance = -1f;
            _lastEditModeTimestamp = 0d;

            ResolveSceneReferences(false);
            RefreshManualAnchorCaches();

            if (_visualView == null)
            {
                _visualView = GetComponent<CourseGuideVisualView>();
            }
        }

        private void OnDisable()
        {
            UnsubscribeRoute();
            if (_visualView != null)
            {
                _visualView.HideImmediate();
            }
            ResolveCustomVisual()?.HideImmediate();
        }

        private void OnValidate()
        {
            _branchGroupTolerance = Mathf.Max(0f, _branchGroupTolerance);
            _branchDirectionProbeDistance = Mathf.Max(5f, _branchDirectionProbeDistance);
            _defaultLeadInDistance = Mathf.Max(5f, _defaultLeadInDistance);
            _defaultLeadInSeconds = Mathf.Max(0.2f, _defaultLeadInSeconds);
            _minTimeBasedLeadDistance = Mathf.Max(5f, _minTimeBasedLeadDistance);
            _maxTimeBasedLeadDistance = Mathf.Max(_minTimeBasedLeadDistance, _maxTimeBasedLeadDistance);
            _iconSize = new Vector2(Mathf.Max(32f, _iconSize.x), Mathf.Max(32f, _iconSize.y));
            _fadeInDuration = Mathf.Max(0f, _fadeInDuration);
            _fadeOutDuration = Mathf.Max(0f, _fadeOutDuration);
            _lastActiveSourceSummary = null;
        }

        private void LateUpdate()
        {
            if (_evaluator == null)
            {
                _evaluator = new CourseGuideEvaluator();
            }

            if (_visualView != null)
            {
                _visualView.ApplyLayout(
                    _canvasSortingOrder,
                    _screenAnchor,
                    _anchoredOffset,
                    _iconSize,
                    _uniformScale);
            }

            if (!Application.isPlaying)
            {
                UpdateEditModePreview();
                return;
            }

            if (_previewEnabled)
            {
                RenderPreviewSignal(Time.unscaledTime);
                return;
            }

            UpdateRuntime();
        }

        /// <summary>
        /// UI階層（VisualView・Canvas・Anchor・Overlay）を自動構築する（CustomEditor から呼び出し）。
        /// </summary>
        public void BuildOrRepairUI()
        {
            if (_visualView == null)
            {
                _visualView = GetComponent<CourseGuideVisualView>();
                if (_visualView == null)
                {
                    _visualView = gameObject.AddComponent<CourseGuideVisualView>();
                }
            }

            _visualView.EnsureHierarchy(_canvasSortingOrder);
            _visualView.ApplyLayout(_canvasSortingOrder, _screenAnchor, _anchoredOffset, _iconSize, _uniformScale);

            if (!Application.isPlaying && _previewEnabled)
            {
                RenderPreviewSignal(_previewElapsed);
            }
            else if (!Application.isPlaying)
            {
                _visualView.HideImmediate();
            }
        }

        /// <summary>
        /// 現在のパターン推奨サイズを固定ボックスサイズへ反映する。
        /// </summary>
        public void ApplyRecommendedSizeForCurrentPattern()
        {
            if (CourseGuidePatternCatalog.TryGetBuiltIn(_patternType, out CourseGuidePatternCatalog.PatternDescriptor desc)
                && desc.Layout == CourseGuidePatternLayout.AnchoredBox)
            {
                _iconSize = desc.RecommendedSize;
                if (_visualView != null)
                {
                    _visualView.ApplyLayout(_canvasSortingOrder, _screenAnchor, _anchoredOffset, _iconSize, _uniformScale);
                }
            }
        }

        /// <summary>
        /// CustomFreeRect で手動ドラッグした RectTransform の位置・サイズをインスペクター値へ取り込む。
        /// </summary>
        public bool SyncOffsetFromRectTransform()
        {
            if (_visualView == null)
            {
                return false;
            }

            if (!_visualView.TryReadCurrentRectTransform(out Vector2 pos, out Vector2 size, out float scale))
            {
                return false;
            }

            _anchoredOffset = pos;
            _iconSize = new Vector2(Mathf.Max(32f, size.x), Mathf.Max(32f, size.y));
            _uniformScale = Mathf.Clamp(scale, 0.25f, 2.5f);
            return true;
        }

        /// <summary>
        /// 全手動ポイントの AnchorTransform 距離キャッシュを再計算する。
        /// </summary>
        public void RefreshManualAnchorCaches()
        {
            CourseSpline main = MainSpline;
            if (main == null || _manualPoints == null)
            {
                return;
            }

            for (int i = 0; i < _manualPoints.Count; i++)
            {
                ManualGuidePoint point = _manualPoints[i];
                if (point != null && point.PositionMode == CourseGuidePointPositionMode.AnchorTransform)
                {
                    CourseGuideEvaluator.TryResolveManualPointDistance(main, point, true, out _, out _);
                }
            }
        }

        /// <summary>
        /// シーン参照を明示的に再検索する。
        /// </summary>
        public void ResolveSceneReferences(bool forceSearch)
        {
            if (!forceSearch && _referencesResolved)
            {
                return;
            }

            _referencesResolved = true;

            if (_raceManager == null)
            {
                _raceManager = FindFirstObjectByType<RaceManager>();
            }

            if (_playerManager == null)
            {
                _playerManager = _raceManager != null && _raceManager.PlayerManager != null
                    ? _raceManager.PlayerManager
                    : FindFirstObjectByType<PlayerManager>();
            }

            if (_courseNetwork == null)
            {
                _courseNetwork = FindFirstObjectByType<CourseNetwork>();
            }

            if (_courseSpline == null)
            {
                _courseSpline = _courseNetwork != null && _courseNetwork.MainSpline != null
                    ? _courseNetwork.MainSpline
                    : FindFirstObjectByType<CourseSpline>();
            }
        }

        /// <summary>
        /// EditMode プレビューの 1 ステップ更新（CustomEditor の EditorApplication.update からも駆動可能）。
        /// </summary>
        public void StepEditModePreview(double editorTimeNow)
        {
            if (Application.isPlaying)
            {
                return;
            }

            if (!_previewEnabled)
            {
                if (_visualView != null)
                {
                    _visualView.HideImmediate();
                }
                ResolveCustomVisual()?.HideImmediate();
                return;
            }

            if (_previewAnimateInEditMode)
            {
                if (_lastEditModeTimestamp > 0d)
                {
                    float dt = Mathf.Clamp((float)(editorTimeNow - _lastEditModeTimestamp), 0f, 0.1f);
                    _previewElapsed += dt;
                }
                _lastEditModeTimestamp = editorTimeNow;
            }
            else
            {
                _lastEditModeTimestamp = editorTimeNow;
            }

            if (_visualView != null)
            {
                _visualView.ApplyLayout(_canvasSortingOrder, _screenAnchor, _anchoredOffset, _iconSize, _uniformScale);
            }

            RenderPreviewSignal(_previewElapsed);
        }

        private void UpdateEditModePreview()
        {
            if (!_previewEnabled)
            {
                if (_visualView != null)
                {
                    _visualView.HideImmediate();
                }
                ResolveCustomVisual()?.HideImmediate();
                return;
            }

            RenderPreviewSignal(_previewElapsed);
        }

        private void UpdateRuntime()
        {
            if (!_referencesResolved)
            {
                ResolveSceneReferences(false);
            }

            // レース状態による表示許可判定（Minimap / PlayerPoseStatusUI と統一）
            if (!IsAllowedByRaceState())
            {
                FadeAndRenderInactive(Time.deltaTime, Time.time);
                return;
            }

            CourseSpline mainSpline = MainSpline;
            if (mainSpline == null || mainSpline.TotalLength <= 0f)
            {
                FadeAndRenderInactive(Time.deltaTime, Time.time);
                return;
            }

            SyncRouteSubscription();

            if (!TryBuildPlayerState(mainSpline, out CourseGuidePlayerState playerState))
            {
                FadeAndRenderInactive(Time.deltaTime, Time.time);
                return;
            }

            // リトライ等で距離が大きく戻ったら分岐確定抑制フラグを解除
            if (_lastMainDistance >= 0f && playerState.MainDistance + 20f < _lastMainDistance)
            {
                _hasCommittedCurrentFork = false;
                _lastCommittedForkDistance = -9999f;
            }
            _lastMainDistance = playerState.MainDistance;

            CourseGuideEvaluationConfig evalConfig = BuildEvaluationConfig();
            CourseGuideSignal rawSignal = _evaluator.Evaluate(
                _courseNetwork,
                mainSpline,
                _branchOverrides,
                _manualPoints,
                in playerState,
                in evalConfig,
                out _lastActiveSourceSummary);

            float dt = Time.deltaTime;
            if (rawSignal.IsActive)
            {
                float step = _fadeInDuration > 0.001f ? dt / _fadeInDuration : 1f;
                _currentVisibility = Mathf.MoveTowards(_currentVisibility, 1f, step);
                rawSignal.Visibility = _currentVisibility;
                _lastRenderedSignal = rawSignal;
            }
            else
            {
                float step = _fadeOutDuration > 0.001f ? dt / _fadeOutDuration : 1f;
                _currentVisibility = Mathf.MoveTowards(_currentVisibility, 0f, step);
                _lastRenderedSignal.IsActive = false;
                _lastRenderedSignal.Visibility = _currentVisibility;
                _lastRenderedSignal.Time = Time.time;
            }

            RenderSignal(in _lastRenderedSignal);
        }

        private void FadeAndRenderInactive(float dt, float time)
        {
            float step = _fadeOutDuration > 0.001f ? dt / _fadeOutDuration : 1f;
            _currentVisibility = Mathf.MoveTowards(_currentVisibility, 0f, step);
            _lastRenderedSignal.IsActive = false;
            _lastRenderedSignal.Visibility = _currentVisibility;
            _lastRenderedSignal.Time = time;
            _lastActiveSourceSummary = null;
            RenderSignal(in _lastRenderedSignal);
        }

        private void RenderPreviewSignal(float time)
        {
            Vector2 primaryVec = CourseGuideDirectionUtility.ToVector(_previewDirection, _previewCustomAngleDeg);
            Vector2 secondaryVec = CourseGuideDirectionUtility.ToVector(_previewSecondaryDirection);

            CourseGuideSignal signal = new CourseGuideSignal
            {
                IsActive = true,
                Visibility = 1f,
                Proximity = _previewProximity,
                DisplayMode = _previewDisplayMode,
                PrimaryDirection = _previewDirection,
                PrimaryVector = primaryVec,
                SecondaryVector = secondaryVec,
                ContextKind = _previewContextKind,
                HighlightSide = _previewDisplayMode == CourseGuideDisplayMode.SplitTwoWay
                    ? _previewHighlightSide
                    : CourseGuideHighlightSide.None,
                PrimaryColor = _primaryColor,
                SecondaryColor = _secondaryColor,
                WarningColor = _warningColor,
                Time = time,
                IsCardinalPrimary = CourseGuideDirectionUtility.IsCardinal(_previewDirection)
            };

            CourseGuideEvaluator.ApplyViewFlipPolicy(ref signal, _previewViewFlip, _viewFlipBehavior);
            _lastRenderedSignal = signal;
            _lastActiveSourceSummary = "Preview";
            RenderSignal(in signal);
        }

        private void RenderSignal(in CourseGuideSignal signal)
        {
            ICourseGuideVisual customVisual = ResolveCustomVisual();
            if (_visualView != null)
            {
                _visualView.Render(
                    _patternType,
                    _customShader,
                    _customShaderLayout,
                    customVisual,
                    in signal,
                    _glowStrength,
                    _animationSpeed,
                    _lineThicknessScale,
                    _edgeSweepThickness,
                    _edgeSweepMargin);
            }
            else if (_patternType == CourseGuidePatternType.CustomVisual && customVisual != null)
            {
                if (signal.Visibility > 0.001f)
                {
                    customVisual.ApplySignal(in signal);
                }
                else
                {
                    customVisual.HideImmediate();
                }
            }
        }

        private bool IsAllowedByRaceState()
        {
            if (!_hideOutsideRacing || _raceManager == null)
            {
                return true;
            }

            IReadOnlyRacerData playerData = _raceManager.PlayerData;
            if (playerData != null && playerData.IsFinished)
            {
                return false;
            }

            ERaceState state = _raceManager.State;
            if (state == ERaceState.Racing)
            {
                return true;
            }

            if (_keepVisibleDuringResumeCountdown
                && state == ERaceState.Countdown
                && _raceManager.IsResumeCountdownRunning)
            {
                return true;
            }

            return false;
        }

        private bool TryBuildPlayerState(CourseSpline mainSpline, out CourseGuidePlayerState state)
        {
            state = default;

            if (_playerManager != null)
            {
                ICourseRoute route = _playerManager.CourseRoute;
                CourseBranch currentBranch = route != null ? route.CurrentBranch : null;

                float mainDistance;
                if (route != null)
                {
                    mainDistance = route.CourseDistance;
                }
                else if (_raceManager != null && _raceManager.PlayerData != null)
                {
                    mainDistance = _raceManager.PlayerData.DistanceOnCourse;
                }
                else
                {
                    mainDistance = mainSpline.FindNearestDistance(_playerManager.Transform.position);
                }

                float branchDistance = currentBranch != null && currentBranch.Spline != null
                    ? currentBranch.Spline.FindNearestDistance(_playerManager.Transform.position)
                    : 0f;

                state = new CourseGuidePlayerState
                {
                    MainDistance = mainDistance,
                    BranchDistance = branchDistance,
                    CurrentBranch = currentBranch,
                    IsInForkZone = route != null && route.IsInForkZone,
                    ForwardSpeed = _playerManager.ForwardSpeed,
                    ViewFlip = _playerManager.Effects != null ? _playerManager.Effects.ViewFlip : EViewFlip.None,
                    HasCommittedCurrentFork = _hasCommittedCurrentFork,
                    LastCommittedForkDistance = _lastCommittedForkDistance,
                    Time = Time.time
                };
                return true;
            }

            if (_fallbackPlayerTarget != null)
            {
                float dist = mainSpline.FindNearestDistance(_fallbackPlayerTarget.position);
                state = new CourseGuidePlayerState
                {
                    MainDistance = dist,
                    BranchDistance = 0f,
                    CurrentBranch = null,
                    IsInForkZone = false,
                    ForwardSpeed = 50f,
                    ViewFlip = EViewFlip.None,
                    HasCommittedCurrentFork = false,
                    LastCommittedForkDistance = -9999f,
                    Time = Time.time
                };
                return true;
            }

            return false;
        }

        public CourseGuideEvaluationConfig BuildEvaluationConfig()
        {
            return new CourseGuideEvaluationConfig
            {
                AutoDetectBranches = _autoDetectBranches,
                DefaultBranchGuidanceMode = _defaultBranchGuidanceMode,
                BranchGroupTolerance = _branchGroupTolerance,
                BranchDirectionProbeDistance = _branchDirectionProbeDistance,
                BranchExitAfterDistance = _branchExitAfterDistance,
                SnapNearCardinalDirections = _snapNearCardinalDirections,
                CardinalSnapThresholdDegrees = _cardinalSnapThresholdDegrees,
                TimingMode = _timingMode,
                DefaultLeadInDistance = _defaultLeadInDistance,
                DefaultLeadInSeconds = _defaultLeadInSeconds,
                MinTimeBasedLeadDistance = _minTimeBasedLeadDistance,
                MaxTimeBasedLeadDistance = _maxTimeBasedLeadDistance,
                ViewFlipBehavior = _viewFlipBehavior,
                PrimaryColor = _primaryColor,
                SecondaryColor = _secondaryColor,
                WarningColor = _warningColor
            };
        }

        private void SyncRouteSubscription()
        {
            ICourseRoute route = _playerManager != null ? _playerManager.CourseRoute : null;
            if (route == _subscribedRoute)
            {
                return;
            }

            UnsubscribeRoute();
            _subscribedRoute = route;
            if (_subscribedRoute != null)
            {
                _subscribedRoute.RouteCommitted += OnRouteCommitted;
            }
        }

        private void UnsubscribeRoute()
        {
            if (_subscribedRoute != null)
            {
                _subscribedRoute.RouteCommitted -= OnRouteCommitted;
                _subscribedRoute = null;
            }
        }

        private void OnRouteCommitted(CourseBranch committedBranch)
        {
            _hasCommittedCurrentFork = true;
            if (committedBranch != null)
            {
                _lastCommittedForkDistance = committedBranch.ForkDistance;
            }
            else if (_subscribedRoute != null)
            {
                _lastCommittedForkDistance = _subscribedRoute.CourseDistance;
            }
        }

        private ICourseGuideVisual ResolveCustomVisual()
        {
            if (_cachedCustomVisualSource != _customVisualComponent)
            {
                _cachedCustomVisualSource = _customVisualComponent;
                _cachedCustomVisual = _customVisualComponent as ICourseGuideVisual;
            }
            return _cachedCustomVisual;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (_alwaysShowSceneGizmos)
            {
                DrawCourseGuideGizmos(false);
            }
        }

        private void OnDrawGizmosSelected()
        {
            DrawCourseGuideGizmos(true);
        }

        private void DrawCourseGuideGizmos(bool isSelected)
        {
            CourseSpline main = MainSpline;
            if (main == null || main.TotalLength <= 0f)
            {
                return;
            }

            float alphaScale = isSelected ? 1.0f : 0.65f;

            // 手動ポイントの区間と目標地点を描画
            if (_manualPoints != null)
            {
                for (int i = 0; i < _manualPoints.Count; i++)
                {
                    ManualGuidePoint point = _manualPoints[i];
                    if (point == null || !point.Enabled)
                    {
                        continue;
                    }

                    if (!CourseGuideEvaluator.TryResolveManualPointDistance(main, point, true, out CourseSpline spline, out float targetDist))
                    {
                        continue;
                    }

                    float leadDist = point.UseCustomTiming ? point.LeadInDistance : _defaultLeadInDistance;
                    float startDist = Mathf.Max(0f, targetDist - leadDist);
                    float endDist = Mathf.Min(spline.TotalLength, targetDist + Mathf.Max(0f, point.ExitAfterDistance));

                    DrawSplineRangeGizmo(spline, startDist, targetDist, new Color(0.2f, 0.92f, 1f, 0.9f * alphaScale));
                    if (endDist > targetDist)
                    {
                        DrawSplineRangeGizmo(spline, targetDist, endDist, new Color(1f, 0.6f, 0.15f, 0.9f * alphaScale));
                    }

                    Vector3 targetPos = spline.EvaluatePositionByDistance(targetDist);
                    Vector3 right = spline.EvaluateRightByDistance(targetDist);
                    Vector3 up = spline.EvaluateUpByDistance(targetDist);
                    float radius = Mathf.Max(4f, spline.GetTunnelRadiusByDistance(targetDist));
                    Vector2 dir2D = CourseGuideDirectionUtility.ToVector(point.PrimaryDirection, point.CustomPrimaryAngleDeg);
                    Vector3 worldDir = (right * dir2D.x + up * dir2D.y).normalized;

                    Color markerCol = point.ContextKind == CourseGuideContextKind.Underpass
                        ? new Color(1f, 0.62f, 0.14f, alphaScale)
                        : new Color(0.25f, 0.95f, 1f, alphaScale);

                    Gizmos.color = markerCol;
                    Gizmos.DrawSphere(targetPos, 1.8f);
                    DrawCrossSectionRingGizmo(targetPos, right, up, radius, markerCol);
                    Gizmos.DrawLine(targetPos, targetPos + worldDir * (radius * 0.9f));
                    Gizmos.DrawSphere(targetPos + worldDir * (radius * 0.9f), 1.4f);
                }
            }

            // 自動検出された分岐の開始区間を描画
            if (_autoDetectBranches && _courseNetwork != null && _courseNetwork.ConfiguredBranches != null)
            {
                IReadOnlyList<CourseBranch> branches = _courseNetwork.ConfiguredBranches;
                for (int i = 0; i < branches.Count; i++)
                {
                    CourseBranch branch = branches[i];
                    if (branch == null || branch.MainSpline != main)
                    {
                        continue;
                    }

                    branch.Rebuild();
                    if (!branch.IsValid)
                    {
                        continue;
                    }

                    float startDist = Mathf.Max(0f, branch.ForkDistance - _defaultLeadInDistance);
                    DrawSplineRangeGizmo(main, startDist, branch.ForkDistance, new Color(0.35f, 1f, 0.65f, 0.75f * alphaScale));
                    Vector3 forkPos = main.EvaluatePositionByDistance(branch.ForkDistance);
                    Vector3 forkRight = main.EvaluateRightByDistance(branch.ForkDistance);
                    Vector3 forkUp = main.EvaluateUpByDistance(branch.ForkDistance);
                    float forkRadius = Mathf.Max(4f, main.GetTunnelRadiusByDistance(branch.ForkDistance));
                    DrawCrossSectionRingGizmo(forkPos, forkRight, forkUp, forkRadius, new Color(0.35f, 1f, 0.65f, alphaScale));
                }
            }
        }

        private static void DrawCrossSectionRingGizmo(Vector3 center, Vector3 right, Vector3 up, float radius, Color color)
        {
            Gizmos.color = color;
            const int segs = 24;
            Vector3 prev = center + right * radius;
            for (int i = 1; i <= segs; i++)
            {
                float rad = (float)i / segs * Mathf.PI * 2f;
                Vector3 next = center + (right * Mathf.Cos(rad) + up * Mathf.Sin(rad)) * radius;
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }

        private static void DrawSplineRangeGizmo(CourseSpline spline, float startDist, float endDist, Color color)
        {
            if (endDist <= startDist + 0.1f)
            {
                return;
            }

            Gizmos.color = color;
            const int steps = 20;
            Vector3 prev = spline.EvaluatePositionByDistance(startDist);
            for (int s = 1; s <= steps; s++)
            {
                float d = Mathf.Lerp(startDist, endDist, (float)s / steps);
                Vector3 next = spline.EvaluatePositionByDistance(d);
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }
#endif
    }
}
