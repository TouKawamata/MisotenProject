using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AT_Murayama.CourseGuideUI.Editor
{
    /// <summary>
    /// CourseGuideUIController 専用 CustomEditor（[MenuItem] は一切使用せず、全操作をインスペクター内で完結）。
    /// ・UI階層自動構築／自己完結プレハブ書き出し
    /// ・パターン即切替グリッド＆EditModeライブプレビュー（非再生でGameView確認＆位置調整可能）
    /// ・Scene View 上での手動スプライン地点ドラッグ編集ハンドル
    /// ・自動単体テスト実行ボタン
    /// </summary>
    [CustomEditor(typeof(CourseGuideUIController))]
    public sealed class CourseGuideUIControllerEditor : UnityEditor.Editor
    {
        private const string DefaultPrefabFolder = "Assets/Deverop/AT_Murayama/CourseGuideUI/Prefabs";
        private const string DefaultPrefabPath = DefaultPrefabFolder + "/CourseGuideUI.prefab";

        private SerializedProperty _patternTypeProp;
        private SerializedProperty _customShaderProp;
        private SerializedProperty _customShaderLayoutProp;
        private SerializedProperty _customVisualProp;

        private SerializedProperty _sortingOrderProp;
        private SerializedProperty _screenAnchorProp;
        private SerializedProperty _anchoredOffsetProp;
        private SerializedProperty _iconSizeProp;
        private SerializedProperty _uniformScaleProp;

        private SerializedProperty _primaryColorProp;
        private SerializedProperty _secondaryColorProp;
        private SerializedProperty _warningColorProp;
        private SerializedProperty _glowStrengthProp;
        private SerializedProperty _animationSpeedProp;
        private SerializedProperty _lineThicknessScaleProp;
        private SerializedProperty _edgeThicknessProp;
        private SerializedProperty _edgeMarginProp;
        private SerializedProperty _fadeInProp;
        private SerializedProperty _fadeOutProp;

        private SerializedProperty _raceManagerProp;
        private SerializedProperty _playerManagerProp;
        private SerializedProperty _courseNetworkProp;
        private SerializedProperty _courseSplineProp;
        private SerializedProperty _fallbackTargetProp;
        private SerializedProperty _hideOutsideRacingProp;
        private SerializedProperty _keepVisibleDuringResumeProp;

        private SerializedProperty _autoDetectBranchesProp;
        private SerializedProperty _defaultBranchModeProp;
        private SerializedProperty _branchGroupTolProp;
        private SerializedProperty _branchProbeDistProp;
        private SerializedProperty _branchExitAfterProp;
        private SerializedProperty _snapCardinalProp;
        private SerializedProperty _snapThresholdProp;
        private SerializedProperty _branchOverridesProp;

        private SerializedProperty _timingModeProp;
        private SerializedProperty _defaultLeadDistProp;
        private SerializedProperty _defaultLeadSecProp;
        private SerializedProperty _minTimeLeadProp;
        private SerializedProperty _maxTimeLeadProp;
        private SerializedProperty _viewFlipBehaviorProp;
        private SerializedProperty _manualPointsProp;
        private SerializedProperty _alwaysShowSceneGizmosProp;

        private SerializedProperty _previewEnabledProp;
        private SerializedProperty _previewDisplayModeProp;
        private SerializedProperty _previewDirectionProp;
        private SerializedProperty _previewCustomAngleProp;
        private SerializedProperty _previewSecondaryDirProp;
        private SerializedProperty _previewContextProp;
        private SerializedProperty _previewHighlightProp;
        private SerializedProperty _previewProximityProp;
        private SerializedProperty _previewViewFlipProp;
        private SerializedProperty _previewAnimateProp;

        private enum ScenePickMode
        {
            None = 0,
            AddNewPoint = 1,
            RelocateExistingPoint = 2
        }

        private bool _foldLayout = true;
        private bool _foldAppearance = false;
        private bool _foldBranches = true;
        private bool _foldManualPoints = true;
        private bool _foldTimingAndRefs = false;
        private bool _showSceneHandles = true;
        private bool _syncSecondaryOnColorPreset = true;
        private ScenePickMode _scenePickMode = ScenePickMode.None;
        private int _pickRelocateIndex = -1;
        private CourseGuideContextKind _pickNewContext = CourseGuideContextKind.Underpass;
        private CourseGuideDirection _pickNewDirection = CourseGuideDirection.Down;
        private readonly HashSet<int> _expandedPointDetails = new HashSet<int>();
        private readonly Vector3[] _sceneLineBuffer = new Vector3[24];
        private string _lastTestSummary = "";
        private bool _lastTestPassed = true;

        private GUIStyle _headerStyle;
        private GUIStyle _boxStyle;
        private GUIStyle _activeButtonStyle;
        private bool _isSubscribedEditorUpdate;

        private void OnEnable()
        {
            _patternTypeProp = serializedObject.FindProperty("_patternType");
            _customShaderProp = serializedObject.FindProperty("_customShader");
            _customShaderLayoutProp = serializedObject.FindProperty("_customShaderLayout");
            _customVisualProp = serializedObject.FindProperty("_customVisualComponent");

            _sortingOrderProp = serializedObject.FindProperty("_canvasSortingOrder");
            _screenAnchorProp = serializedObject.FindProperty("_screenAnchor");
            _anchoredOffsetProp = serializedObject.FindProperty("_anchoredOffset");
            _iconSizeProp = serializedObject.FindProperty("_iconSize");
            _uniformScaleProp = serializedObject.FindProperty("_uniformScale");

            _primaryColorProp = serializedObject.FindProperty("_primaryColor");
            _secondaryColorProp = serializedObject.FindProperty("_secondaryColor");
            _warningColorProp = serializedObject.FindProperty("_warningColor");
            _glowStrengthProp = serializedObject.FindProperty("_glowStrength");
            _animationSpeedProp = serializedObject.FindProperty("_animationSpeed");
            _lineThicknessScaleProp = serializedObject.FindProperty("_lineThicknessScale");
            _edgeThicknessProp = serializedObject.FindProperty("_edgeSweepThickness");
            _edgeMarginProp = serializedObject.FindProperty("_edgeSweepMargin");
            _fadeInProp = serializedObject.FindProperty("_fadeInDuration");
            _fadeOutProp = serializedObject.FindProperty("_fadeOutDuration");

            _raceManagerProp = serializedObject.FindProperty("_raceManager");
            _playerManagerProp = serializedObject.FindProperty("_playerManager");
            _courseNetworkProp = serializedObject.FindProperty("_courseNetwork");
            _courseSplineProp = serializedObject.FindProperty("_courseSpline");
            _fallbackTargetProp = serializedObject.FindProperty("_fallbackPlayerTarget");
            _hideOutsideRacingProp = serializedObject.FindProperty("_hideOutsideRacing");
            _keepVisibleDuringResumeProp = serializedObject.FindProperty("_keepVisibleDuringResumeCountdown");

            _autoDetectBranchesProp = serializedObject.FindProperty("_autoDetectBranches");
            _defaultBranchModeProp = serializedObject.FindProperty("_defaultBranchGuidanceMode");
            _branchGroupTolProp = serializedObject.FindProperty("_branchGroupTolerance");
            _branchProbeDistProp = serializedObject.FindProperty("_branchDirectionProbeDistance");
            _branchExitAfterProp = serializedObject.FindProperty("_branchExitAfterDistance");
            _snapCardinalProp = serializedObject.FindProperty("_snapNearCardinalDirections");
            _snapThresholdProp = serializedObject.FindProperty("_cardinalSnapThresholdDegrees");
            _branchOverridesProp = serializedObject.FindProperty("_branchOverrides");

            _timingModeProp = serializedObject.FindProperty("_timingMode");
            _defaultLeadDistProp = serializedObject.FindProperty("_defaultLeadInDistance");
            _defaultLeadSecProp = serializedObject.FindProperty("_defaultLeadInSeconds");
            _minTimeLeadProp = serializedObject.FindProperty("_minTimeBasedLeadDistance");
            _maxTimeLeadProp = serializedObject.FindProperty("_maxTimeBasedLeadDistance");
            _viewFlipBehaviorProp = serializedObject.FindProperty("_viewFlipBehavior");
            _manualPointsProp = serializedObject.FindProperty("_manualPoints");
            _alwaysShowSceneGizmosProp = serializedObject.FindProperty("_alwaysShowSceneGizmos");

            _previewEnabledProp = serializedObject.FindProperty("_previewEnabled");
            _previewDisplayModeProp = serializedObject.FindProperty("_previewDisplayMode");
            _previewDirectionProp = serializedObject.FindProperty("_previewDirection");
            _previewCustomAngleProp = serializedObject.FindProperty("_previewCustomAngleDeg");
            _previewSecondaryDirProp = serializedObject.FindProperty("_previewSecondaryDirection");
            _previewContextProp = serializedObject.FindProperty("_previewContextKind");
            _previewHighlightProp = serializedObject.FindProperty("_previewHighlightSide");
            _previewProximityProp = serializedObject.FindProperty("_previewProximity");
            _previewViewFlipProp = serializedObject.FindProperty("_previewViewFlip");
            _previewAnimateProp = serializedObject.FindProperty("_previewAnimateInEditMode");

            if (!_isSubscribedEditorUpdate)
            {
                EditorApplication.update += OnEditorUpdate;
                _isSubscribedEditorUpdate = true;
            }
        }

        private void OnDisable()
        {
            if (_isSubscribedEditorUpdate)
            {
                EditorApplication.update -= OnEditorUpdate;
                _isSubscribedEditorUpdate = false;
            }
        }

        private void OnEditorUpdate()
        {
            if (Application.isPlaying || target == null)
            {
                return;
            }

            CourseGuideUIController controller = target as CourseGuideUIController;
            if (controller == null || !controller.isActiveAndEnabled || !controller.PreviewEnabled)
            {
                return;
            }

            controller.StepEditModePreview(EditorApplication.timeSinceStartup);
            if (controller.PreviewAnimateInEditMode)
            {
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }
        }

        private void EnsureStyles()
        {
            if (_headerStyle == null)
            {
                _headerStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 12
                };
            }

            if (_boxStyle == null)
            {
                _boxStyle = new GUIStyle("box")
                {
                    padding = new RectOffset(8, 8, 6, 6)
                };
            }

            if (_activeButtonStyle == null)
            {
                _activeButtonStyle = new GUIStyle(GUI.skin.button)
                {
                    fontStyle = FontStyle.Bold
                };
            }
        }

        public override void OnInspectorGUI()
        {
            EnsureStyles();
            serializedObject.Update();
            CourseGuideUIController controller = (CourseGuideUIController)target;

            DrawSetupToolbar(controller);
            EditorGUILayout.Space(4f);
            DrawPatternSelector(controller);
            EditorGUILayout.Space(4f);
            DrawQuickColorSection();
            EditorGUILayout.Space(4f);
            DrawLivePreviewSection(controller);
            EditorGUILayout.Space(4f);
            DrawLayoutSection(controller);
            EditorGUILayout.Space(4f);
            DrawAppearanceSection();
            EditorGUILayout.Space(4f);
            DrawBranchSection(controller);
            EditorGUILayout.Space(4f);
            DrawManualPointsSection(controller);
            EditorGUILayout.Space(4f);
            DrawTimingAndReferencesSection(controller);

            if (serializedObject.ApplyModifiedProperties())
            {
                if (!Application.isPlaying)
                {
                    controller.StepEditModePreview(EditorApplication.timeSinceStartup);
                    UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                }
            }
        }

        private void DrawSetupToolbar(CourseGuideUIController controller)
        {
            EditorGUILayout.BeginVertical(_boxStyle);
            EditorGUILayout.LabelField("コース進路ガイドUI（SF指向ポインター・拡張パターン対応）", _headerStyle);

            bool hasUi = controller.VisualView != null && controller.VisualView.HasValidHierarchy;
            if (!hasUi)
            {
                EditorGUILayout.HelpBox(
                    "UI階層が未構築です。下の「UI階層を自動構築」を押すと Canvas と描画レイヤーが自動生成されます。",
                    MessageType.Warning);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("UI階層を自動構築 / 修復", GUILayout.Height(28f)))
            {
                Undo.RecordObject(controller, "Build CourseGuideUI Hierarchy");
                controller.BuildOrRepairUI();
                EditorUtility.SetDirty(controller);
            }

            if (GUILayout.Button("自己完結プレハブ保存", GUILayout.Height(28f)))
            {
                SaveSelfContainedPrefab(controller);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("シーン参照を再検索"))
            {
                Undo.RecordObject(controller, "Resolve CourseGuideUI Scene References");
                controller.ResolveSceneReferences(true);
                controller.RefreshManualAnchorCaches();
                EditorUtility.SetDirty(controller);
            }

            if (GUILayout.Button("自動単体テスト実行 (全10項目)"))
            {
                _lastTestPassed = CourseGuideSelfTest.RunAll(out _lastTestSummary);
            }
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_lastTestSummary))
            {
                EditorGUILayout.HelpBox(_lastTestSummary, _lastTestPassed ? MessageType.Info : MessageType.Error);
            }

            if (Application.isPlaying)
            {
                CourseGuideSignal sig = controller.LastRenderedSignal;
                string status = sig.IsActive
                    ? $"表示中: {controller.LastActiveSourceSummary} / 方向:{sig.PrimaryDirection} / モード:{sig.DisplayMode} / 接近:{sig.Proximity:P0}"
                    : "待機中（ガイド区間外）";
                EditorGUILayout.HelpBox(status, MessageType.None);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawPatternSelector(CourseGuideUIController controller)
        {
            EditorGUILayout.BeginVertical(_boxStyle);
            EditorGUILayout.LabelField("ビジュアルパターン切替（将来拡張対応）", _headerStyle);

            CourseGuidePatternType current = (CourseGuidePatternType)_patternTypeProp.intValue;

            // 組み込み4パターンを2列グリッドでワンクリック切替
            CourseGuidePatternCatalog.PatternDescriptor[] builtIns = CourseGuidePatternCatalog.BuiltInPatterns;
            for (int i = 0; i < builtIns.Length; i += 2)
            {
                EditorGUILayout.BeginHorizontal();
                DrawPatternButton(builtIns[i].Type, builtIns[i].ShortLabel, current);
                if (i + 1 < builtIns.Length)
                {
                    DrawPatternButton(builtIns[i + 1].Type, builtIns[i + 1].ShortLabel, current);
                }
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.BeginHorizontal();
            DrawPatternButton(CourseGuidePatternType.CustomShader, "Custom Shader", current);
            DrawPatternButton(CourseGuidePatternType.CustomVisual, "Custom Visual", current);
            EditorGUILayout.EndHorizontal();

            if (CourseGuidePatternCatalog.TryGetBuiltIn(current, out CourseGuidePatternCatalog.PatternDescriptor desc))
            {
                EditorGUILayout.HelpBox(desc.Description, MessageType.None);
                if (desc.Layout == CourseGuidePatternLayout.AnchoredBox)
                {
                    if (GUILayout.Button($"推奨サイズ ({desc.RecommendedSize.x:F0}x{desc.RecommendedSize.y:F0}) を適用"))
                    {
                        Undo.RecordObject(controller, "Apply Recommended Pattern Size");
                        controller.ApplyRecommendedSizeForCurrentPattern();
                        serializedObject.Update();
                    }
                }
            }
            else if (current == CourseGuidePatternType.CustomShader)
            {
                EditorGUILayout.PropertyField(_customShaderProp);
                EditorGUILayout.PropertyField(_customShaderLayoutProp);
                EditorGUILayout.HelpBox(
                    "CourseGuideCommon.cginc をインクルードした独自 .shader を割り当てるだけで新パターンを即検証できます。",
                    MessageType.Info);
            }
            else if (current == CourseGuidePatternType.CustomVisual)
            {
                EditorGUILayout.PropertyField(_customVisualProp);
                if (_customVisualProp.objectReferenceValue != null && !(_customVisualProp.objectReferenceValue is ICourseGuideVisual))
                {
                    EditorGUILayout.HelpBox(
                        "指定されたコンポーネントは ICourseGuideVisual を実装していません。",
                        MessageType.Error);
                }
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawPatternButton(CourseGuidePatternType type, string label, CourseGuidePatternType current)
        {
            bool isSelected = type == current;
            Color prevBg = GUI.backgroundColor;
            if (isSelected)
            {
                GUI.backgroundColor = new Color(0.35f, 0.85f, 1f, 1f);
            }

            if (GUILayout.Button(isSelected ? $"● {label}" : label, isSelected ? _activeButtonStyle : GUI.skin.button, GUILayout.Height(24f)))
            {
                _patternTypeProp.intValue = (int)type;
            }

            GUI.backgroundColor = prevBg;
        }

        private void DrawQuickColorSection()
        {
            EditorGUILayout.BeginVertical(_boxStyle);
            EditorGUILayout.LabelField("矢印・ポインター色（クイック基本色切替）", _headerStyle);

            EditorGUILayout.PropertyField(_primaryColorProp, new GUIContent("矢印・ポインター色"));

            EditorGUILayout.BeginHorizontal();
            DrawColorPresetButton("シアン", CourseGuideColorPreset.Cyan, new Color(0.45f, 0.92f, 1f, 1f));
            DrawColorPresetButton("警告イエロー", CourseGuideColorPreset.WarningYellow, new Color(1f, 0.88f, 0.35f, 1f));
            DrawColorPresetButton("警告オレンジ", CourseGuideColorPreset.WarningAmber, new Color(1f, 0.65f, 0.3f, 1f));
            DrawColorPresetButton("警戒レッド", CourseGuideColorPreset.AlertRed, new Color(1f, 0.42f, 0.40f, 1f));
            DrawColorPresetButton("グリーン", CourseGuideColorPreset.NeonGreen, new Color(0.45f, 0.95f, 0.65f, 1f));
            EditorGUILayout.EndHorizontal();

            _syncSecondaryOnColorPreset = EditorGUILayout.ToggleLeft(
                "プリセット切替時にリング等の副カラー・警告色も合わせて統一する（OFFで矢印色のみ変更）",
                _syncSecondaryOnColorPreset);

            EditorGUILayout.EndVertical();
        }

        private void DrawColorPresetButton(string label, CourseGuideColorPreset preset, Color buttonTint)
        {
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = buttonTint;
            if (GUILayout.Button(label, GUILayout.Height(24f)))
            {
                CourseGuideUIController.GetColorPreset(preset, out Color primary, out Color secondary, out Color warning);
                _primaryColorProp.colorValue = primary;
                if (_syncSecondaryOnColorPreset)
                {
                    _secondaryColorProp.colorValue = secondary;
                    _warningColorProp.colorValue = warning;
                }
            }
            GUI.backgroundColor = prevBg;
        }

        private void DrawLivePreviewSection(CourseGuideUIController controller)
        {
            EditorGUILayout.BeginVertical(_boxStyle);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("EditMode ライブプレビュー（再生不要で確認・位置調整）", _headerStyle);
            bool previewOn = _previewEnabledProp.boolValue;
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = previewOn ? new Color(0.3f, 0.95f, 0.55f, 1f) : prevBg;
            if (GUILayout.Button(previewOn ? "プレビュー: ON" : "プレビュー: OFF", GUILayout.Width(120f), GUILayout.Height(22f)))
            {
                _previewEnabledProp.boolValue = !previewOn;
                if (!previewOn && (controller.VisualView == null || !controller.VisualView.HasValidHierarchy))
                {
                    controller.BuildOrRepairUI();
                }
            }
            GUI.backgroundColor = prevBg;
            EditorGUILayout.EndHorizontal();

            if (_previewEnabledProp.boolValue)
            {
                // 4方向クイック切替ボタン
                EditorGUILayout.BeginHorizontal();
                DrawPreviewDirButton("← 左", CourseGuideDirection.Left);
                DrawPreviewDirButton("↑ 上", CourseGuideDirection.Up);
                DrawPreviewDirButton("↓ 下", CourseGuideDirection.Down);
                DrawPreviewDirButton("→ 右", CourseGuideDirection.Right);
                EditorGUILayout.EndHorizontal();

                // 状況プリセットクイック切替
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("分岐（片側）"))
                {
                    _previewContextProp.intValue = (int)CourseGuideContextKind.Branch;
                    _previewDisplayModeProp.intValue = (int)CourseGuideDisplayMode.SingleDirection;
                    _previewDirectionProp.intValue = (int)CourseGuideDirection.Right;
                }
                if (GUILayout.Button("分岐（両側）"))
                {
                    _previewContextProp.intValue = (int)CourseGuideContextKind.Branch;
                    _previewDisplayModeProp.intValue = (int)CourseGuideDisplayMode.SplitTwoWay;
                    _previewDirectionProp.intValue = (int)CourseGuideDirection.Right;
                    _previewSecondaryDirProp.intValue = (int)CourseGuideDirection.Left;
                }
                if (GUILayout.Button("橋の下（下降）"))
                {
                    _previewContextProp.intValue = (int)CourseGuideContextKind.Underpass;
                    _previewDisplayModeProp.intValue = (int)CourseGuideDisplayMode.SingleDirection;
                    _previewDirectionProp.intValue = (int)CourseGuideDirection.Down;
                }
                if (GUILayout.Button("斜め（右上）"))
                {
                    _previewContextProp.intValue = (int)CourseGuideContextKind.Turn;
                    _previewDisplayModeProp.intValue = (int)CourseGuideDisplayMode.SingleDirection;
                    _previewDirectionProp.intValue = (int)CourseGuideDirection.UpRight;
                }
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.PropertyField(_previewDisplayModeProp, new GUIContent("表示モード"));
                EditorGUILayout.PropertyField(_previewDirectionProp, new GUIContent("主方向"));
                if ((CourseGuideDirection)_previewDirectionProp.intValue == CourseGuideDirection.CustomAngle)
                {
                    EditorGUILayout.PropertyField(_previewCustomAngleProp, new GUIContent("主方向 角度(度)"));
                }
                if ((CourseGuideDisplayMode)_previewDisplayModeProp.intValue == CourseGuideDisplayMode.SplitTwoWay)
                {
                    EditorGUILayout.PropertyField(_previewSecondaryDirProp, new GUIContent("副方向"));
                    EditorGUILayout.PropertyField(_previewHighlightProp, new GUIContent("強調側"));
                }
                EditorGUILayout.PropertyField(_previewContextProp, new GUIContent("状況種別"));
                EditorGUILayout.PropertyField(_previewProximityProp, new GUIContent("接近度 (0〜1)"));
                EditorGUILayout.PropertyField(_previewViewFlipProp, new GUIContent("擬似 ViewFlip"));
                EditorGUILayout.PropertyField(_previewAnimateProp, new GUIContent("EditMode アニメ再生"));
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawPreviewDirButton(string label, CourseGuideDirection dir)
        {
            bool selected = (CourseGuideDirection)_previewDirectionProp.intValue == dir;
            Color prev = GUI.backgroundColor;
            if (selected)
            {
                GUI.backgroundColor = new Color(0.4f, 0.85f, 1f, 1f);
            }
            if (GUILayout.Button(label))
            {
                _previewDirectionProp.intValue = (int)dir;
            }
            GUI.backgroundColor = prev;
        }

        private void DrawLayoutSection(CourseGuideUIController controller)
        {
            _foldLayout = EditorGUILayout.Foldout(_foldLayout, "画面配置・サイズ調整（人間による調整用）", true, EditorStyles.foldoutHeader);
            if (!_foldLayout)
            {
                return;
            }

            EditorGUILayout.BeginVertical(_boxStyle);
            EditorGUILayout.PropertyField(_sortingOrderProp, new GUIContent("Canvas Sorting Order"));
            EditorGUILayout.PropertyField(_screenAnchorProp, new GUIContent("配置アンカー"));

            bool isFreeRect = (CourseGuideScreenAnchor)_screenAnchorProp.intValue == CourseGuideScreenAnchor.CustomFreeRect;
            if (!isFreeRect)
            {
                EditorGUILayout.PropertyField(_anchoredOffsetProp, new GUIContent("オフセット (px)"));
                EditorGUILayout.PropertyField(_iconSizeProp, new GUIContent("アイコン領域サイズ (px)"));
                EditorGUILayout.PropertyField(_uniformScaleProp, new GUIContent("スケール倍率"));
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "自由配置モード中：子オブジェクト「GuideIconAnchor」の RectTransform を Scene ビューで直接ドラッグして位置・サイズを調整できます。",
                    MessageType.Info);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("GuideIconAnchor を選択して自由調整"))
            {
                if (controller.VisualView == null || !controller.VisualView.HasValidHierarchy)
                {
                    controller.BuildOrRepairUI();
                }

                _screenAnchorProp.intValue = (int)CourseGuideScreenAnchor.CustomFreeRect;
                serializedObject.ApplyModifiedProperties();
                if (controller.VisualView != null && controller.VisualView.AnchoredContainer != null)
                {
                    Selection.activeGameObject = controller.VisualView.AnchoredContainer.gameObject;
                }
            }

            if (GUILayout.Button("RectTransform位置を数値へ同期"))
            {
                Undo.RecordObject(controller, "Sync CourseGuideUI Offset From RectTransform");
                if (controller.SyncOffsetFromRectTransform())
                {
                    serializedObject.Update();
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private void DrawAppearanceSection()
        {
            _foldAppearance = EditorGUILayout.Foldout(_foldAppearance, "カラー・発光・フェード・エッジ調整", true, EditorStyles.foldoutHeader);
            if (!_foldAppearance)
            {
                return;
            }

            EditorGUILayout.BeginVertical(_boxStyle);
            EditorGUILayout.PropertyField(_primaryColorProp, new GUIContent("主カラー"));
            EditorGUILayout.PropertyField(_secondaryColorProp, new GUIContent("副カラー"));
            EditorGUILayout.PropertyField(_warningColorProp, new GUIContent("警告・天井カラー"));
            EditorGUILayout.PropertyField(_glowStrengthProp, new GUIContent("発光の強さ"));
            EditorGUILayout.PropertyField(_animationSpeedProp, new GUIContent("アニメーション速度"));
            EditorGUILayout.PropertyField(_lineThicknessScaleProp, new GUIContent("線の太さ倍率"));
            EditorGUILayout.PropertyField(_edgeThicknessProp, new GUIContent("EdgeSweep 帯の太さ"));
            EditorGUILayout.PropertyField(_edgeMarginProp, new GUIContent("EdgeSweep 端からの余白"));
            EditorGUILayout.PropertyField(_fadeInProp, new GUIContent("フェードイン時間 (秒)"));
            EditorGUILayout.PropertyField(_fadeOutProp, new GUIContent("フェードアウト時間 (秒)"));
            EditorGUILayout.EndVertical();
        }

        private void DrawBranchSection(CourseGuideUIController controller)
        {
            _foldBranches = EditorGUILayout.Foldout(_foldBranches, "分岐の自動検出（基本片側＋両対応）", true, EditorStyles.foldoutHeader);
            if (!_foldBranches)
            {
                return;
            }

            EditorGUILayout.BeginVertical(_boxStyle);
            EditorGUILayout.PropertyField(_autoDetectBranchesProp, new GUIContent("CourseNetwork から自動検出"));
            if (_autoDetectBranchesProp.boolValue)
            {
                EditorGUILayout.PropertyField(_defaultBranchModeProp, new GUIContent("既定の案内方式"));
                EditorGUILayout.PropertyField(_branchGroupTolProp, new GUIContent("同地点グループ化幅 (m)"));
                EditorGUILayout.PropertyField(_branchProbeDistProp, new GUIContent("方向算出先読み距離 (m)"));
                EditorGUILayout.PropertyField(_branchExitAfterProp, new GUIContent("通過後の最小余韻距離 (m)"));
                EditorGUILayout.PropertyField(_snapCardinalProp, new GUIContent("4方向へ自動スナップ優先"));
                if (_snapCardinalProp.boolValue)
                {
                    EditorGUILayout.PropertyField(_snapThresholdProp, new GUIContent("4方向スナップ許容角 (度)"));
                }

                // シーン内の CourseNetwork 分岐を一覧表示
                CourseNetwork network = controller.CourseNetwork;
                CourseSpline main = controller.MainSpline;
                if (network != null && main != null && network.ConfiguredBranches != null && network.ConfiguredBranches.Count > 0)
                {
                    EditorGUILayout.Space(4f);
                    EditorGUILayout.LabelField("検出された CourseBranch 一覧:", EditorStyles.miniBoldLabel);
                    IReadOnlyList<CourseBranch> branches = network.ConfiguredBranches;
                    for (int i = 0; i < branches.Count; i++)
                    {
                        CourseBranch b = branches[i];
                        if (b == null)
                        {
                            continue;
                        }

                        b.Rebuild();
                        EditorGUILayout.BeginHorizontal();
                        if (b.IsValid)
                        {
                            Vector2 rawVec = CourseGuideEvaluator.ComputeBranchSplitVector(main, b, _branchProbeDistProp.floatValue);
                            CourseGuideDirection dir = CourseGuideDirectionUtility.ClassifyVector(
                                rawVec,
                                _snapCardinalProp.boolValue,
                                _snapThresholdProp.floatValue,
                                out _);
                            EditorGUILayout.LabelField($"・{b.name}  ({b.ForkDistance:F1}m / 自動方向: {dir})", EditorStyles.miniLabel);
                        }
                        else
                        {
                            EditorGUILayout.LabelField($"・{b.name}  (未構築/無効)", EditorStyles.miniLabel);
                        }

                        if (GUILayout.Button("個別上書き追加", GUILayout.Width(100f)))
                        {
                            AddBranchOverrideIfMissing(b);
                        }
                        EditorGUILayout.EndHorizontal();
                    }
                }

                EditorGUILayout.Space(4f);
                EditorGUILayout.PropertyField(_branchOverridesProp, new GUIContent("分岐ごとの個別上書きリスト"), true);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawManualPointsSection(CourseGuideUIController controller)
        {
            _foldManualPoints = EditorGUILayout.Foldout(_foldManualPoints, $"手動スプライン地点（橋の下・任意箇所：{_manualPointsProp.arraySize}件）", true, EditorStyles.foldoutHeader);
            if (!_foldManualPoints)
            {
                return;
            }

            EditorGUILayout.BeginVertical(_boxStyle);

            CourseSpline main = controller.MainSpline;
            if (main == null || main.TotalLength <= 0f)
            {
                EditorGUILayout.HelpBox(
                    "CourseSpline が未接続（または長さ0）のため、Scene ビューにギズモ・ハンドルを表示できません。\n下のボタンでシーン内の CourseSpline を自動取得するか、詳細欄へ割り当ててください。",
                    MessageType.Warning);
                if (GUILayout.Button("シーンから CourseSpline / CourseNetwork を自動取得", GUILayout.Height(24f)))
                {
                    Undo.RecordObject(controller, "Resolve CourseSpline");
                    controller.ResolveSceneReferences(true);
                    EditorUtility.SetDirty(controller);
                    serializedObject.Update();
                }
            }
            else
            {
                EditorGUILayout.LabelField($"接続中スプライン: {main.name}（全長 {main.TotalLength:F1}m）", EditorStyles.miniLabel);
            }

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(_alwaysShowSceneGizmosProp, new GUIContent("未選択時もギズモ表示"));
            _showSceneHandles = EditorGUILayout.ToggleLeft("Scene ドラッグ編集", _showSceneHandles, GUILayout.Width(135f));
            EditorGUILayout.EndHorizontal();

            // Scene ビュー クリック配置モード（一番直感的な配置方法）
            bool isAddingPick = _scenePickMode == ScenePickMode.AddNewPoint;
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = isAddingPick ? new Color(1f, 0.72f, 0.25f, 1f) : new Color(0.45f, 0.9f, 1f, 1f);
            if (GUILayout.Button(
                isAddingPick
                    ? "クリック配置モード中（Scene上のスプラインをクリック／押して終了）"
                    : "Sceneビューをクリックして地点を追加（橋の下・任意箇所）",
                GUILayout.Height(28f)))
            {
                if (isAddingPick)
                {
                    CancelScenePickMode();
                }
                else
                {
                    _scenePickMode = ScenePickMode.AddNewPoint;
                    _pickRelocateIndex = -1;
                    _pickNewContext = CourseGuideContextKind.Underpass;
                    _pickNewDirection = CourseGuideDirection.Down;
                    SceneView.RepaintAll();
                }
            }
            GUI.backgroundColor = prevBg;

            if (_scenePickMode != ScenePickMode.None)
            {
                EditorGUILayout.HelpBox(
                    _scenePickMode == ScenePickMode.AddNewPoint
                        ? "Scene ビューでスプライン（または橋の下付近）へマウスを合わせ、左クリックでその地点に追加します（右クリック／Escで終了）。"
                        : $"地点 [#{_pickRelocateIndex}] の位置変更中：Scene ビューで移動先のスプライン上を左クリックしてください（右クリック／Escで終了）。",
                    MessageType.Info);
            }

            // カメラ位置へ即追加ボタン
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("＋ 今のカメラ位置に「橋の下」を追加"))
            {
                float dist = ResolveCameraPivotDistanceOnSpline(main, 150f + _manualPointsProp.arraySize * 100f);
                int idx = AddManualPointPreset(CourseGuideContextKind.Underpass, CourseGuideDirection.Down, "Bridge Underpass", dist);
                FocusSceneViewOnSplineDistance(main, dist);
                _expandedPointDetails.Remove(idx);
            }
            if (GUILayout.Button("＋ 今のカメラ位置に「任意方向」を追加"))
            {
                float dist = ResolveCameraPivotDistanceOnSpline(main, 150f + _manualPointsProp.arraySize * 100f);
                int idx = AddManualPointPreset(CourseGuideContextKind.Turn, CourseGuideDirection.Right, "Custom Turn", dist);
                FocusSceneViewOnSplineDistance(main, dist);
                _expandedPointDetails.Remove(idx);
            }
            EditorGUILayout.EndHorizontal();

            // 各手動地点のカードUI（距離スライダー・カメラ移動・クリック再配置・4方向クイック切替）
            int removeIndex = -1;
            for (int i = 0; i < _manualPointsProp.arraySize; i++)
            {
                SerializedProperty elem = _manualPointsProp.GetArrayElementAtIndex(i);
                if (DrawManualPointCard(controller, main, i, elem))
                {
                    removeIndex = i;
                }
            }

            if (removeIndex >= 0)
            {
                if (_pickRelocateIndex == removeIndex)
                {
                    CancelScenePickMode();
                }
                _manualPointsProp.DeleteArrayElementAtIndex(removeIndex);
            }

            if (_manualPointsProp.arraySize > 0)
            {
                if (GUILayout.Button("全 AnchorTransform を最寄りスプライン距離へ焼き込み"))
                {
                    Undo.RecordObject(controller, "Snap Manual Guide Points");
                    SnapAllAnchorTransformsToDistances(controller);
                }
            }

            EditorGUILayout.EndVertical();
        }

        /// <summary>
        /// 手動ポイント1件分のカードUIを描画する。削除ボタンが押されたら true を返す。
        /// </summary>
        private bool DrawManualPointCard(CourseGuideUIController controller, CourseSpline main, int index, SerializedProperty elem)
        {
            SerializedProperty enabledProp = elem.FindPropertyRelative("Enabled");
            SerializedProperty noteProp = elem.FindPropertyRelative("Note");
            SerializedProperty branchProp = elem.FindPropertyRelative("TargetBranch");
            SerializedProperty posModeProp = elem.FindPropertyRelative("PositionMode");
            SerializedProperty distProp = elem.FindPropertyRelative("TargetDistance");
            SerializedProperty anchorProp = elem.FindPropertyRelative("AnchorTransform");
            SerializedProperty dirProp = elem.FindPropertyRelative("PrimaryDirection");
            SerializedProperty contextProp = elem.FindPropertyRelative("ContextKind");
            SerializedProperty modeProp = elem.FindPropertyRelative("DisplayMode");
            SerializedProperty secondaryDirProp = elem.FindPropertyRelative("SecondaryDirection");
            SerializedProperty highlightProp = elem.FindPropertyRelative("HighlightSide");
            SerializedProperty customAngleProp = elem.FindPropertyRelative("CustomPrimaryAngleDeg");
            SerializedProperty useCustomTimingProp = elem.FindPropertyRelative("UseCustomTiming");
            SerializedProperty leadDistProp = elem.FindPropertyRelative("LeadInDistance");
            SerializedProperty leadSecProp = elem.FindPropertyRelative("LeadInSeconds");
            SerializedProperty exitAfterProp = elem.FindPropertyRelative("ExitAfterDistance");
            SerializedProperty useCustomColorsProp = elem.FindPropertyRelative("UseCustomColors");
            SerializedProperty customPrimaryColProp = elem.FindPropertyRelative("CustomPrimaryColor");
            SerializedProperty customWarnColProp = elem.FindPropertyRelative("CustomWarningColor");

            CourseBranch targetBranch = branchProp.objectReferenceValue as CourseBranch;
            CourseSpline activeSpline = targetBranch != null && targetBranch.Spline != null ? targetBranch.Spline : main;
            float maxLen = activeSpline != null && activeSpline.TotalLength > 0f ? activeSpline.TotalLength : 1000f;

            bool isRelocatingThis = _scenePickMode == ScenePickMode.RelocateExistingPoint && _pickRelocateIndex == index;

            EditorGUILayout.Space(3f);
            Color prevBg = GUI.backgroundColor;
            if (isRelocatingThis)
            {
                GUI.backgroundColor = new Color(1f, 0.85f, 0.45f, 1f);
            }
            EditorGUILayout.BeginVertical("helpbox");
            GUI.backgroundColor = prevBg;

            // 1行目：有効・名前・Scene移動・クリック変更・カメラ位置・削除
            EditorGUILayout.BeginHorizontal();
            enabledProp.boolValue = EditorGUILayout.Toggle(enabledProp.boolValue, GUILayout.Width(16f));
            EditorGUILayout.LabelField($"#{index}", EditorStyles.boldLabel, GUILayout.Width(26f));
            noteProp.stringValue = EditorGUILayout.TextField(noteProp.stringValue);

            if (GUILayout.Button("移動", GUILayout.Width(40f)))
            {
                FocusSceneViewOnSplineDistance(activeSpline, distProp.floatValue);
            }

            Color prevBtn = GUI.backgroundColor;
            if (isRelocatingThis)
            {
                GUI.backgroundColor = new Color(1f, 0.7f, 0.2f, 1f);
            }
            if (GUILayout.Button(isRelocatingThis ? "終了" : "クリック配置", GUILayout.Width(76f)))
            {
                if (isRelocatingThis)
                {
                    CancelScenePickMode();
                }
                else
                {
                    _scenePickMode = ScenePickMode.RelocateExistingPoint;
                    _pickRelocateIndex = index;
                    posModeProp.intValue = (int)CourseGuidePointPositionMode.SplineDistance;
                    SceneView.RepaintAll();
                }
            }
            GUI.backgroundColor = prevBtn;

            if (GUILayout.Button("カメラへ", GUILayout.Width(58f)))
            {
                posModeProp.intValue = (int)CourseGuidePointPositionMode.SplineDistance;
                distProp.floatValue = ResolveCameraPivotDistanceOnSpline(activeSpline, distProp.floatValue);
                SceneView.RepaintAll();
            }

            bool requestDelete = GUILayout.Button("×", GUILayout.Width(22f));
            EditorGUILayout.EndHorizontal();

            // 2行目：距離スライダー（または AnchorTransform）
            CourseGuidePointPositionMode posMode = (CourseGuidePointPositionMode)posModeProp.intValue;
            if (posMode == CourseGuidePointPositionMode.SplineDistance)
            {
                EditorGUI.BeginChangeCheck();
                float newDist = EditorGUILayout.Slider($"距離 (0〜{maxLen:F0}m)", distProp.floatValue, 0f, maxLen);
                if (EditorGUI.EndChangeCheck())
                {
                    distProp.floatValue = newDist;
                    SceneView.RepaintAll();
                }
            }
            else
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PropertyField(anchorProp, new GUIContent("基準オブジェクト"));
                if (GUILayout.Button("距離へ反映", GUILayout.Width(72f)) && anchorProp.objectReferenceValue is Transform tr && activeSpline != null)
                {
                    distProp.floatValue = activeSpline.FindNearestDistance(tr.position);
                    SceneView.RepaintAll();
                }
                EditorGUILayout.EndHorizontal();
            }

            // 3行目：4方向クイックボタン＋状況
            EditorGUILayout.BeginHorizontal();
            DrawPointDirMiniButton("←左", CourseGuideDirection.Left, dirProp);
            DrawPointDirMiniButton("↑上", CourseGuideDirection.Up, dirProp);
            DrawPointDirMiniButton("↓下", CourseGuideDirection.Down, dirProp);
            DrawPointDirMiniButton("→右", CourseGuideDirection.Right, dirProp);
            contextProp.intValue = (int)(CourseGuideContextKind)EditorGUILayout.EnumPopup((CourseGuideContextKind)contextProp.intValue, GUILayout.Width(135f));
            EditorGUILayout.EndHorizontal();

            // 詳細折りたたみ
            bool expanded = _expandedPointDetails.Contains(index);
            bool nextExpanded = EditorGUILayout.Foldout(expanded, "詳細設定（対象分岐・Transform追従・斜め・リード距離・色）", true);
            if (nextExpanded != expanded)
            {
                if (nextExpanded) _expandedPointDetails.Add(index);
                else _expandedPointDetails.Remove(index);
            }

            if (nextExpanded)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(branchProp, new GUIContent("対象分岐（空で本線）"));
                EditorGUILayout.PropertyField(posModeProp, new GUIContent("位置指定方式"));
                if (posMode == CourseGuidePointPositionMode.AnchorTransform)
                {
                    EditorGUILayout.PropertyField(anchorProp, new GUIContent("基準 Transform"));
                }
                EditorGUILayout.PropertyField(modeProp, new GUIContent("表示モード"));
                EditorGUILayout.PropertyField(dirProp, new GUIContent("主方向（斜め/任意角含む）"));
                if ((CourseGuideDirection)dirProp.intValue == CourseGuideDirection.CustomAngle)
                {
                    EditorGUILayout.PropertyField(customAngleProp, new GUIContent("主方向 角度(度)"));
                }
                if ((CourseGuideDisplayMode)modeProp.intValue == CourseGuideDisplayMode.SplitTwoWay)
                {
                    EditorGUILayout.PropertyField(secondaryDirProp, new GUIContent("副方向"));
                    EditorGUILayout.PropertyField(highlightProp, new GUIContent("強調側"));
                }
                EditorGUILayout.PropertyField(exitAfterProp, new GUIContent("通過後の余韻距離 (m)"));
                EditorGUILayout.PropertyField(useCustomTimingProp, new GUIContent("個別リード距離/時間を上書き"));
                if (useCustomTimingProp.boolValue)
                {
                    EditorGUILayout.PropertyField(leadDistProp, new GUIContent("開始距離 (m手前)"));
                    EditorGUILayout.PropertyField(leadSecProp, new GUIContent("開始時間 (秒前)"));
                }
                EditorGUILayout.PropertyField(useCustomColorsProp, new GUIContent("個別カラーを上書き"));
                if (useCustomColorsProp.boolValue)
                {
                    EditorGUILayout.PropertyField(customPrimaryColProp, new GUIContent("個別 主カラー"));
                    EditorGUILayout.PropertyField(customWarnColProp, new GUIContent("個別 警告カラー"));
                }
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.EndVertical();
            return requestDelete;
        }

        private static void DrawPointDirMiniButton(string label, CourseGuideDirection dir, SerializedProperty dirProp)
        {
            bool selected = (CourseGuideDirection)dirProp.intValue == dir;
            Color prev = GUI.backgroundColor;
            if (selected)
            {
                GUI.backgroundColor = new Color(0.4f, 0.88f, 1f, 1f);
            }
            if (GUILayout.Button(label, GUILayout.Height(20f)))
            {
                dirProp.intValue = (int)dir;
            }
            GUI.backgroundColor = prev;
        }

        private void CancelScenePickMode()
        {
            _scenePickMode = ScenePickMode.None;
            _pickRelocateIndex = -1;
            SceneView.RepaintAll();
            Repaint();
        }

        private void DrawTimingAndReferencesSection(CourseGuideUIController controller)
        {
            _foldTimingAndRefs = EditorGUILayout.Foldout(_foldTimingAndRefs, "表示タイミング・ViewFlip・外部参照", true, EditorStyles.foldoutHeader);
            if (!_foldTimingAndRefs)
            {
                return;
            }

            EditorGUILayout.BeginVertical(_boxStyle);
            EditorGUILayout.PropertyField(_timingModeProp, new GUIContent("開始タイミング方式"));
            if ((CourseGuideTriggerTimingMode)_timingModeProp.intValue == CourseGuideTriggerTimingMode.FixedDistance)
            {
                EditorGUILayout.PropertyField(_defaultLeadDistProp, new GUIContent("既定 開始距離 (m手前)"));
            }
            else
            {
                EditorGUILayout.PropertyField(_defaultLeadSecProp, new GUIContent("既定 開始時間 (秒前)"));
                EditorGUILayout.PropertyField(_minTimeLeadProp, new GUIContent("最小リード距離 (m)"));
                EditorGUILayout.PropertyField(_maxTimeLeadProp, new GUIContent("最大リード距離 (m)"));
            }

            EditorGUILayout.Space(4f);
            EditorGUILayout.PropertyField(_viewFlipBehaviorProp, new GUIContent("ViewFlip（視界反転）時の挙動"));

            EditorGUILayout.Space(4f);
            EditorGUILayout.PropertyField(_hideOutsideRacingProp, new GUIContent("開始前・ゴール後は非表示"));
            EditorGUILayout.PropertyField(_keepVisibleDuringResumeProp, new GUIContent("復帰カウントダウン中は維持"));
            EditorGUILayout.PropertyField(_raceManagerProp);
            EditorGUILayout.PropertyField(_playerManagerProp);
            EditorGUILayout.PropertyField(_courseNetworkProp);
            EditorGUILayout.PropertyField(_courseSplineProp);
            EditorGUILayout.PropertyField(_fallbackTargetProp);
            EditorGUILayout.EndVertical();
        }

        private void OnSceneGUI()
        {
            CourseGuideUIController controller = (CourseGuideUIController)target;
            CourseSpline main = controller.MainSpline;
            if (main == null || main.TotalLength <= 0f)
            {
                return;
            }

            List<ManualGuidePoint> points = controller.ManualPoints;

            // 1. 既存手動地点の大きなトンネルリング＋太線区間＋3D自由ドラッグハンドル（曲線スプラインに滑らか吸着）
            if (_showSceneHandles && points != null)
            {
                for (int i = 0; i < points.Count; i++)
                {
                    ManualGuidePoint point = points[i];
                    if (point == null || !point.Enabled)
                    {
                        continue;
                    }

                    if (!CourseGuideEvaluator.TryResolveManualPointDistance(main, point, true, out CourseSpline spline, out float dist))
                    {
                        continue;
                    }

                    float leadDist = point.UseCustomTiming ? point.LeadInDistance : controller.DefaultLeadInDistance;
                    float startDist = Mathf.Max(0f, dist - leadDist);
                    float endDist = Mathf.Min(spline.TotalLength, dist + Mathf.Max(0f, point.ExitAfterDistance));

                    DrawSceneSplineThickRange(spline, startDist, dist, new Color(0.2f, 0.92f, 1f, 0.9f), 4f);
                    if (endDist > dist)
                    {
                        DrawSceneSplineThickRange(spline, dist, endDist, new Color(1f, 0.62f, 0.14f, 0.95f), 4f);
                    }

                    Vector3 pos = spline.EvaluatePositionByDistance(dist);
                    Vector3 forward = spline.EvaluateForwardByDistance(dist);
                    Vector3 right = spline.EvaluateRightByDistance(dist);
                    Vector3 up = spline.EvaluateUpByDistance(dist);
                    float radius = Mathf.Max(4f, spline.GetTunnelRadiusByDistance(dist));
                    float handleSize = Mathf.Max(2.2f, HandleUtility.GetHandleSize(pos) * 0.24f);

                    Color col = point.ContextKind == CourseGuideContextKind.Underpass
                        ? new Color(1f, 0.62f, 0.14f, 1f)
                        : new Color(0.25f, 0.95f, 1f, 1f);

                    Handles.color = col;
                    Handles.DrawWireDisc(pos, forward, radius);

                    Vector2 dir2D = CourseGuideDirectionUtility.ToVector(point.PrimaryDirection, point.CustomPrimaryAngleDeg);
                    Vector3 worldDir = (right * dir2D.x + up * dir2D.y).normalized;
                    Handles.DrawAAPolyLine(4f, pos, pos + worldDir * (radius * 0.85f));

                    // スプライン距離モードなら 3D FreeMoveHandle で曲線に沿って自由にドラッグ移動可能
                    if (point.PositionMode == CourseGuidePointPositionMode.SplineDistance && _scenePickMode == ScenePickMode.None)
                    {
                        EditorGUI.BeginChangeCheck();
                        Vector3 moved = Handles.FreeMoveHandle(pos, handleSize, Vector3.zero, Handles.SphereHandleCap);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(controller, "Move Manual Guide Point Along Spline");
                            point.TargetDistance = spline.FindNearestDistance(moved);
                            EditorUtility.SetDirty(controller);
                            Repaint();
                        }
                    }

                    Handles.Label(
                        pos + up * (radius * 0.65f + handleSize * 1.4f),
                        $"[#{i}] {point.Note} ({dist:F1}m / {point.PrimaryDirection})");
                }
            }

            // 2. Scene ビュー クリック配置モード（マウスレイをスプライン上へリアルタイム吸着）
            if (_scenePickMode != ScenePickMode.None)
            {
                HandleSceneClickToPlace(controller, main);
            }
        }

        private void HandleSceneClickToPlace(CourseGuideUIController controller, CourseSpline main)
        {
            CourseSpline targetSpline = main;
            if (_scenePickMode == ScenePickMode.RelocateExistingPoint
                && _pickRelocateIndex >= 0
                && _pickRelocateIndex < controller.ManualPoints.Count)
            {
                ManualGuidePoint existing = controller.ManualPoints[_pickRelocateIndex];
                if (existing != null && existing.TargetBranch != null && existing.TargetBranch.Spline != null)
                {
                    targetSpline = existing.TargetBranch.Spline;
                }
            }

            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                e.Use();
                CancelScenePickMode();
                return;
            }

            if (e.type == EventType.MouseDown && e.button == 1 && !e.alt)
            {
                e.Use();
                CancelScenePickMode();
                return;
            }

            // 左クリックで対象選択が外れないよう SceneView の既定コントロールを確保
            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            HandleUtility.AddDefaultControl(controlId);

            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            if (TryFindClosestDistanceToRay(targetSpline, ray, out float hoverDist))
            {
                Vector3 pos = targetSpline.EvaluatePositionByDistance(hoverDist);
                Vector3 forward = targetSpline.EvaluateForwardByDistance(hoverDist);
                Vector3 up = targetSpline.EvaluateUpByDistance(hoverDist);
                float radius = Mathf.Max(4f, targetSpline.GetTunnelRadiusByDistance(hoverDist));

                // ライブカーソル（鮮やかなシアン二重リング＋中心球）
                Handles.color = new Color(0.2f, 1f, 0.85f, 1f);
                Handles.DrawWireDisc(pos, forward, radius);
                Handles.DrawWireDisc(pos, forward, radius * 0.65f);
                Handles.SphereHandleCap(0, pos, Quaternion.identity, Mathf.Max(2f, HandleUtility.GetHandleSize(pos) * 0.22f), EventType.Repaint);
                Handles.Label(pos + up * (radius * 0.7f), $"ここをクリックで配置 ({hoverDist:F1}m)");

                if (e.type == EventType.MouseMove)
                {
                    SceneView.RepaintAll();
                }

                if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
                {
                    e.Use();
                    serializedObject.Update();
                    if (_scenePickMode == ScenePickMode.AddNewPoint)
                    {
                        AddManualPointPreset(_pickNewContext, _pickNewDirection, "Bridge Underpass", hoverDist);
                    }
                    else if (_scenePickMode == ScenePickMode.RelocateExistingPoint
                        && _pickRelocateIndex >= 0
                        && _pickRelocateIndex < _manualPointsProp.arraySize)
                    {
                        SerializedProperty elem = _manualPointsProp.GetArrayElementAtIndex(_pickRelocateIndex);
                        elem.FindPropertyRelative("PositionMode").intValue = (int)CourseGuidePointPositionMode.SplineDistance;
                        elem.FindPropertyRelative("TargetDistance").floatValue = hoverDist;
                    }

                    serializedObject.ApplyModifiedProperties();
                    EditorUtility.SetDirty(controller);
                    CancelScenePickMode();
                    return;
                }
            }

            // Scene View 上部に操作ヒントバナーを表示
            Handles.BeginGUI();
            Rect bannerRect = new Rect(16f, 16f, 430f, 34f);
            GUI.Box(bannerRect, GUIContent.none, EditorStyles.helpBox);
            GUILayout.BeginArea(bannerRect);
            GUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            GUILayout.Label(
                _scenePickMode == ScenePickMode.AddNewPoint
                    ? "クリック配置中：スプライン上を左クリックで新規追加（Esc/右クリックで終了）"
                    : $"地点 [#{_pickRelocateIndex}] 移動中：左クリックで確定（Esc/右クリックで終了）",
                EditorStyles.boldLabel);
            if (GUILayout.Button("終了", GUILayout.Width(48f)))
            {
                CancelScenePickMode();
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            Handles.EndGUI();
        }

        private void DrawSceneSplineThickRange(CourseSpline spline, float startDist, float endDist, Color color, float width)
        {
            if (endDist <= startDist + 0.1f)
            {
                return;
            }

            int count = _sceneLineBuffer.Length;
            for (int i = 0; i < count; i++)
            {
                float d = Mathf.Lerp(startDist, endDist, (float)i / (count - 1));
                _sceneLineBuffer[i] = spline.EvaluatePositionByDistance(d);
            }

            Handles.color = color;
            Handles.DrawAAPolyLine(width, _sceneLineBuffer);
        }

        /// <summary>
        /// Scene ビューのマウスレイに最も近いスプライン上の距離（m）を2段階探索で求める（コライダー不要）。
        /// </summary>
        private static bool TryFindClosestDistanceToRay(CourseSpline spline, Ray ray, out float bestDistance)
        {
            bestDistance = 0f;
            if (spline == null || spline.TotalLength <= 0f)
            {
                return false;
            }

            float total = spline.TotalLength;
            int coarseSteps = Mathf.Clamp(Mathf.CeilToInt(total / 8f), 64, 320);
            float coarseStepDist = total / coarseSteps;

            float minSqrDist = float.MaxValue;
            float bestD = 0f;
            bool found = false;

            for (int i = 0; i <= coarseSteps; i++)
            {
                float d = i * coarseStepDist;
                Vector3 pt = spline.EvaluatePositionByDistance(d);
                Vector3 toPt = pt - ray.origin;
                if (Vector3.Dot(toPt, ray.direction) <= 0.1f)
                {
                    continue;
                }

                float sqrDist = Vector3.Cross(ray.direction, toPt).sqrMagnitude;
                if (sqrDist < minSqrDist)
                {
                    minSqrDist = sqrDist;
                    bestD = d;
                    found = true;
                }
            }

            if (!found)
            {
                return false;
            }

            // 粗探索の前後区間を16分割して高精度化
            float refineStart = Mathf.Max(0f, bestD - coarseStepDist);
            float refineEnd = Mathf.Min(total, bestD + coarseStepDist);
            for (int i = 0; i <= 16; i++)
            {
                float d = Mathf.Lerp(refineStart, refineEnd, i / 16f);
                Vector3 pt = spline.EvaluatePositionByDistance(d);
                Vector3 toPt = pt - ray.origin;
                if (Vector3.Dot(toPt, ray.direction) <= 0.1f)
                {
                    continue;
                }

                float sqrDist = Vector3.Cross(ray.direction, toPt).sqrMagnitude;
                if (sqrDist < minSqrDist)
                {
                    minSqrDist = sqrDist;
                    bestD = d;
                }
            }

            bestDistance = bestD;
            return true;
        }

        private static float ResolveCameraPivotDistanceOnSpline(CourseSpline spline, float fallbackDistance)
        {
            if (spline == null || spline.TotalLength <= 0f)
            {
                return fallbackDistance;
            }

            SceneView sv = SceneView.lastActiveSceneView;
            if (sv != null)
            {
                return spline.FindNearestDistance(sv.pivot);
            }

            return Mathf.Clamp(fallbackDistance, 0f, spline.TotalLength);
        }

        private static void FocusSceneViewOnSplineDistance(CourseSpline spline, float distance)
        {
            if (spline == null || spline.TotalLength <= 0f)
            {
                return;
            }

            SceneView sv = SceneView.lastActiveSceneView;
            if (sv == null)
            {
                return;
            }

            float d = Mathf.Clamp(distance, 0f, spline.TotalLength);
            Vector3 pos = spline.EvaluatePositionByDistance(d);
            float radius = Mathf.Max(8f, spline.GetTunnelRadiusByDistance(d));
            sv.LookAt(pos, sv.rotation, radius * 3.5f);
            sv.Repaint();
        }

        private void AddBranchOverrideIfMissing(CourseBranch branch)
        {
            for (int i = 0; i < _branchOverridesProp.arraySize; i++)
            {
                SerializedProperty elem = _branchOverridesProp.GetArrayElementAtIndex(i);
                if (elem.FindPropertyRelative("Branch").objectReferenceValue == branch)
                {
                    return;
                }
            }

            int idx = _branchOverridesProp.arraySize;
            _branchOverridesProp.InsertArrayElementAtIndex(idx);
            SerializedProperty added = _branchOverridesProp.GetArrayElementAtIndex(idx);
            added.FindPropertyRelative("Branch").objectReferenceValue = branch;
            added.FindPropertyRelative("OverrideGuidanceMode").boolValue = true;
            added.FindPropertyRelative("GuidanceMode").intValue = (int)CourseGuideBranchGuidanceMode.BranchSideOnly;
            added.FindPropertyRelative("OverrideDirection").boolValue = false;
            added.FindPropertyRelative("OverrideTiming").boolValue = false;
            added.FindPropertyRelative("UseCustomColors").boolValue = false;
        }

        private int AddManualPointPreset(CourseGuideContextKind context, CourseGuideDirection dir, string note, float distance)
        {
            int idx = _manualPointsProp.arraySize;
            _manualPointsProp.InsertArrayElementAtIndex(idx);
            SerializedProperty elem = _manualPointsProp.GetArrayElementAtIndex(idx);
            elem.FindPropertyRelative("Enabled").boolValue = true;
            elem.FindPropertyRelative("Note").stringValue = note;
            elem.FindPropertyRelative("TargetBranch").objectReferenceValue = null;
            elem.FindPropertyRelative("PositionMode").intValue = (int)CourseGuidePointPositionMode.SplineDistance;
            elem.FindPropertyRelative("TargetDistance").floatValue = Mathf.Max(0f, distance);
            elem.FindPropertyRelative("AnchorTransform").objectReferenceValue = null;
            elem.FindPropertyRelative("UseCustomTiming").boolValue = false;
            elem.FindPropertyRelative("LeadInDistance").floatValue = 140f;
            elem.FindPropertyRelative("LeadInSeconds").floatValue = 2.5f;
            elem.FindPropertyRelative("ExitAfterDistance").floatValue = context == CourseGuideContextKind.Underpass ? 18f : 10f;
            elem.FindPropertyRelative("DisplayMode").intValue = (int)CourseGuideDisplayMode.SingleDirection;
            elem.FindPropertyRelative("PrimaryDirection").intValue = (int)dir;
            elem.FindPropertyRelative("ContextKind").intValue = (int)context;
            elem.FindPropertyRelative("HighlightSide").intValue = (int)CourseGuideHighlightSide.None;
            elem.FindPropertyRelative("UseCustomColors").boolValue = false;
            return idx;
        }

        private void SnapAllAnchorTransformsToDistances(CourseGuideUIController controller)
        {
            CourseSpline main = controller.MainSpline;
            if (main == null)
            {
                return;
            }

            List<ManualGuidePoint> points = controller.ManualPoints;
            for (int i = 0; i < points.Count; i++)
            {
                ManualGuidePoint p = points[i];
                if (p == null || p.AnchorTransform == null)
                {
                    continue;
                }

                CourseSpline spline = p.TargetBranch != null ? p.TargetBranch.Spline : main;
                if (spline != null && spline.TotalLength > 0f)
                {
                    p.TargetDistance = spline.FindNearestDistance(p.AnchorTransform.position);
                    p.ResolvedDistance = p.TargetDistance;
                    p.HasResolvedDistance = true;
                }
            }

            serializedObject.Update();
            EditorUtility.SetDirty(controller);
        }

        private static void SaveSelfContainedPrefab(CourseGuideUIController controller)
        {
            controller.BuildOrRepairUI();

            if (!Directory.Exists(DefaultPrefabFolder))
            {
                Directory.CreateDirectory(DefaultPrefabFolder);
                AssetDatabase.Refresh();
            }

            GameObject saved = PrefabUtility.SaveAsPrefabAssetAndConnect(
                controller.gameObject,
                DefaultPrefabPath,
                InteractionMode.UserAction);

            if (saved != null)
            {
                EditorGUIUtility.PingObject(saved);
                Debug.Log($"[CourseGuideUI] 自己完結プレハブを保存しました: {DefaultPrefabPath}", saved);
            }
            else
            {
                Debug.LogError($"[CourseGuideUI] プレハブの保存に失敗しました: {DefaultPrefabPath}", controller);
            }
        }
    }
}
