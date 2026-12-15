using System;
using UnityEngine;
using UnityEngine.UI;

namespace AT_Murayama.CourseGuideUI
{
    /// <summary>
    /// 進路ガイドUIの uGUI Canvas 構築・配置・シェーダーマテリアル更新を担当するビューコンポーネント。
    /// ・パターン別に独立シェーダーを動的ロードし、実行時専用マテリアル（HideAndDontSave）でリークを防止。
    /// ・固定配置ボックスはアンカープリセット＋オフセット調整に加え、CustomFreeRect で RectTransform 直接ドラッグ調整が可能。
    /// ・Update 内の 0 GC Alloc を厳守。
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class CourseGuideVisualView : MonoBehaviour
    {
        private static readonly int GuideParamsId = Shader.PropertyToID("_GuideParams");
        private static readonly int GuideDirsId = Shader.PropertyToID("_GuideDirs");
        private static readonly int GuideFlagsId = Shader.PropertyToID("_GuideFlags");
        private static readonly int GuideStyleId = Shader.PropertyToID("_GuideStyle");
        private static readonly int GuidePrimaryColorId = Shader.PropertyToID("_GuidePrimaryColor");
        private static readonly int GuideSecondaryColorId = Shader.PropertyToID("_GuideSecondaryColor");
        private static readonly int GuideWarningColorId = Shader.PropertyToID("_GuideWarningColor");
        private static readonly int GuideTimeId = Shader.PropertyToID("_GuideTime");

        [Header("生成済み UI 参照（自動構築またはプレハブで保持）")]
        [SerializeField] private Canvas _canvas;
        [SerializeField] private CanvasScaler _canvasScaler;
        [SerializeField] private RectTransform _anchoredContainer;
        [SerializeField] private UnityEngine.UI.RawImage _anchoredImage;
        [SerializeField] private UnityEngine.UI.RawImage _edgeOverlayImage;

        [NonSerialized] private Material _runtimeMaterial;
        [NonSerialized] private Shader _loadedShader;
        [NonSerialized] private bool _shaderMissingLogged;

        public Canvas Canvas => _canvas;
        public RectTransform AnchoredContainer => _anchoredContainer;
        public bool HasValidHierarchy => _canvas != null && _anchoredContainer != null && _anchoredImage != null && _edgeOverlayImage != null;

        private void OnDisable()
        {
            HideImmediate();
            ReleaseRuntimeMaterial();
        }

        private void OnDestroy()
        {
            ReleaseRuntimeMaterial();
        }

        /// <summary>
        /// Canvas・CanvasScaler・固定配置ボックス・全画面エッジ領域を安全に構築する（既存階層があれば再利用）。
        /// </summary>
        public void EnsureHierarchy(int sortingOrder)
        {
            if (_canvas == null)
            {
                Transform existing = transform.Find("CourseGuideUI_Canvas");
                GameObject canvasGo = existing != null
                    ? existing.gameObject
                    : new GameObject("CourseGuideUI_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));

                if (canvasGo.transform.parent != transform)
                {
                    canvasGo.transform.SetParent(transform, false);
                }

                canvasGo.layer = ResolveUILayer();
                _canvas = canvasGo.GetComponent<Canvas>();
                if (_canvas == null)
                {
                    _canvas = canvasGo.AddComponent<Canvas>();
                }

                _canvasScaler = canvasGo.GetComponent<CanvasScaler>();
                if (_canvasScaler == null)
                {
                    _canvasScaler = canvasGo.AddComponent<CanvasScaler>();
                }
            }

            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = sortingOrder;
            _canvas.pixelPerfect = false;
            _canvas.additionalShaderChannels |=
                AdditionalCanvasShaderChannels.TexCoord1 |
                AdditionalCanvasShaderChannels.TexCoord2;

            if (_canvasScaler == null)
            {
                _canvasScaler = _canvas.GetComponent<CanvasScaler>();
                if (_canvasScaler == null)
                {
                    _canvasScaler = _canvas.gameObject.AddComponent<CanvasScaler>();
                }
            }

            _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _canvasScaler.referenceResolution = new Vector2(1920f, 1080f);
            _canvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            _canvasScaler.matchWidthOrHeight = 0.5f;

            // 全画面エッジオーバーレイ（Pattern 03: EdgeSweep 等）
            if (_edgeOverlayImage == null)
            {
                Transform existingEdge = _canvas.transform.Find("EdgeSweepOverlay");
                GameObject edgeGo = existingEdge != null
                    ? existingEdge.gameObject
                    : new GameObject("EdgeSweepOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.RawImage));

                if (edgeGo.transform.parent != _canvas.transform)
                {
                    edgeGo.transform.SetParent(_canvas.transform, false);
                }

                edgeGo.layer = ResolveUILayer();
                RectTransform edgeRect = edgeGo.GetComponent<RectTransform>();
                edgeRect.anchorMin = Vector2.zero;
                edgeRect.anchorMax = Vector2.one;
                edgeRect.pivot = new Vector2(0.5f, 0.5f);
                edgeRect.offsetMin = Vector2.zero;
                edgeRect.offsetMax = Vector2.zero;

                _edgeOverlayImage = edgeGo.GetComponent<UnityEngine.UI.RawImage>();
                if (_edgeOverlayImage == null)
                {
                    _edgeOverlayImage = edgeGo.AddComponent<UnityEngine.UI.RawImage>();
                }
            }

            ConfigureRawImage(_edgeOverlayImage);

            // 人間が位置調整可能な固定配置ボックス（Pattern 01/02/04 等）
            if (_anchoredContainer == null)
            {
                Transform existingBox = _canvas.transform.Find("GuideIconAnchor");
                GameObject boxGo = existingBox != null
                    ? existingBox.gameObject
                    : new GameObject("GuideIconAnchor", typeof(RectTransform));

                if (boxGo.transform.parent != _canvas.transform)
                {
                    boxGo.transform.SetParent(_canvas.transform, false);
                }

                boxGo.layer = ResolveUILayer();
                _anchoredContainer = boxGo.GetComponent<RectTransform>();
                _anchoredContainer.anchorMin = new Vector2(0.5f, 1f);
                _anchoredContainer.anchorMax = new Vector2(0.5f, 1f);
                _anchoredContainer.pivot = new Vector2(0.5f, 0.5f);
                _anchoredContainer.anchoredPosition = new Vector2(0f, -210f);
                _anchoredContainer.sizeDelta = new Vector2(360f, 360f);
            }

            if (_anchoredImage == null)
            {
                Transform existingGraphic = _anchoredContainer.Find("GuideGraphic");
                GameObject graphicGo = existingGraphic != null
                    ? existingGraphic.gameObject
                    : new GameObject("GuideGraphic", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.RawImage));

                if (graphicGo.transform.parent != _anchoredContainer)
                {
                    graphicGo.transform.SetParent(_anchoredContainer, false);
                }

                graphicGo.layer = ResolveUILayer();
                RectTransform gRect = graphicGo.GetComponent<RectTransform>();
                gRect.anchorMin = Vector2.zero;
                gRect.anchorMax = Vector2.one;
                gRect.pivot = new Vector2(0.5f, 0.5f);
                gRect.offsetMin = Vector2.zero;
                gRect.offsetMax = Vector2.zero;

                _anchoredImage = graphicGo.GetComponent<UnityEngine.UI.RawImage>();
                if (_anchoredImage == null)
                {
                    _anchoredImage = graphicGo.AddComponent<UnityEngine.UI.RawImage>();
                }
            }

            ConfigureRawImage(_anchoredImage);
        }

        /// <summary>
        /// 画面配置設定を RectTransform へ反映する。CustomFreeRect 時はユーザーの手動配置を上書きしない。
        /// </summary>
        public void ApplyLayout(
            int sortingOrder,
            CourseGuideScreenAnchor screenAnchor,
            Vector2 anchoredOffset,
            Vector2 iconSize,
            float uniformScale)
        {
            if (_canvas != null && _canvas.sortingOrder != sortingOrder)
            {
                _canvas.sortingOrder = sortingOrder;
            }

            if (_anchoredContainer == null || screenAnchor == CourseGuideScreenAnchor.CustomFreeRect)
            {
                return;
            }

            Vector2 anchor = ResolveAnchorNormalized(screenAnchor);
            _anchoredContainer.anchorMin = anchor;
            _anchoredContainer.anchorMax = anchor;
            _anchoredContainer.pivot = new Vector2(0.5f, 0.5f);
            _anchoredContainer.anchoredPosition = anchoredOffset;
            _anchoredContainer.sizeDelta = new Vector2(Mathf.Max(32f, iconSize.x), Mathf.Max(32f, iconSize.y));
            float s = Mathf.Max(0.1f, uniformScale);
            _anchoredContainer.localScale = new Vector3(s, s, 1f);
        }

        /// <summary>
        /// 現在の RectTransform 位置・サイズをコントローラー側オフセット値として読み取る（自由調整後の数値同期用）。
        /// </summary>
        public bool TryReadCurrentRectTransform(out Vector2 anchoredPosition, out Vector2 sizeDelta, out float scale)
        {
            if (_anchoredContainer == null)
            {
                anchoredPosition = Vector2.zero;
                sizeDelta = new Vector2(360f, 360f);
                scale = 1f;
                return false;
            }

            anchoredPosition = _anchoredContainer.anchoredPosition;
            sizeDelta = _anchoredContainer.sizeDelta;
            scale = _anchoredContainer.localScale.x;
            return true;
        }

        /// <summary>
        /// 信号とパターン設定をビジュアルへ反映する（0 GC）。
        /// </summary>
        public void Render(
            CourseGuidePatternType patternType,
            Shader customShader,
            CourseGuidePatternLayout customShaderLayout,
            ICourseGuideVisual customVisual,
            in CourseGuideSignal signal,
            float glowStrength,
            float animationSpeed,
            float lineThicknessScale,
            float edgeThickness,
            float edgeMargin)
        {
            if (patternType == CourseGuidePatternType.CustomVisual)
            {
                SetRawImageEnabled(_anchoredImage, false);
                SetRawImageEnabled(_edgeOverlayImage, false);

                if (customVisual != null)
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
                return;
            }

            if (customVisual != null)
            {
                customVisual.HideImmediate();
            }

            if (!HasValidHierarchy)
            {
                return;
            }

            if (signal.Visibility <= 0.001f)
            {
                SetRawImageEnabled(_anchoredImage, false);
                SetRawImageEnabled(_edgeOverlayImage, false);
                return;
            }

            Shader shader = CourseGuidePatternCatalog.ResolveShader(patternType, customShader);
            if (shader == null)
            {
                if (!_shaderMissingLogged)
                {
                    _shaderMissingLogged = true;
                    Debug.LogWarning($"[CourseGuideVisualView] パターン {patternType} のシェーダーが見つかりません。", this);
                }
                SetRawImageEnabled(_anchoredImage, false);
                SetRawImageEnabled(_edgeOverlayImage, false);
                return;
            }

            _shaderMissingLogged = false;
            EnsureRuntimeMaterial(shader);

            CourseGuidePatternLayout layout = CourseGuidePatternCatalog.ResolveLayout(patternType, customShaderLayout, customVisual);
            UnityEngine.UI.RawImage activeImage = layout == CourseGuidePatternLayout.FullScreenEdge
                ? _edgeOverlayImage
                : _anchoredImage;
            UnityEngine.UI.RawImage inactiveImage = layout == CourseGuidePatternLayout.FullScreenEdge
                ? _anchoredImage
                : _edgeOverlayImage;

            SetRawImageEnabled(inactiveImage, false);

            if (activeImage.material != _runtimeMaterial)
            {
                activeImage.material = _runtimeMaterial;
                activeImage.SetMaterialDirty();
            }

            SetRawImageEnabled(activeImage, true);

            Rect rect = activeImage.rectTransform.rect;
            float aspect = rect.height > 1e-3f ? rect.width / rect.height : 1f;

            ApplyUniforms(
                _runtimeMaterial,
                in signal,
                glowStrength,
                animationSpeed,
                lineThicknessScale,
                edgeThickness,
                edgeMargin,
                aspect);

            Material rendered = activeImage.materialForRendering;
            if (rendered != null && rendered != _runtimeMaterial)
            {
                ApplyUniforms(
                    rendered,
                    in signal,
                    glowStrength,
                    animationSpeed,
                    lineThicknessScale,
                    edgeThickness,
                    edgeMargin,
                    aspect);
            }
        }

        public void HideImmediate()
        {
            SetRawImageEnabled(_anchoredImage, false);
            SetRawImageEnabled(_edgeOverlayImage, false);
        }

        private void EnsureRuntimeMaterial(Shader shader)
        {
            if (_runtimeMaterial != null && _loadedShader == shader)
            {
                return;
            }

            ReleaseRuntimeMaterial();
            _loadedShader = shader;
            _runtimeMaterial = new Material(shader)
            {
                name = $"CourseGuideUI_Runtime ({shader.name})",
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        private void ReleaseRuntimeMaterial()
        {
            if (_anchoredImage != null && _anchoredImage.material == _runtimeMaterial)
            {
                _anchoredImage.material = null;
            }
            if (_edgeOverlayImage != null && _edgeOverlayImage.material == _runtimeMaterial)
            {
                _edgeOverlayImage.material = null;
            }

            if (_runtimeMaterial != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_runtimeMaterial);
                }
                else
                {
                    DestroyImmediate(_runtimeMaterial);
                }
                _runtimeMaterial = null;
            }

            _loadedShader = null;
        }

        private static void ApplyUniforms(
            Material mat,
            in CourseGuideSignal signal,
            float glowStrength,
            float animationSpeed,
            float lineThicknessScale,
            float edgeThickness,
            float edgeMargin,
            float aspect)
        {
            mat.SetVector(GuideParamsId, new Vector4(
                signal.Visibility,
                signal.Proximity,
                (float)signal.DisplayMode,
                (float)signal.ContextKind));

            mat.SetVector(GuideDirsId, new Vector4(
                signal.PrimaryVector.x,
                signal.PrimaryVector.y,
                signal.SecondaryVector.x,
                signal.SecondaryVector.y));

            mat.SetVector(GuideFlagsId, new Vector4(
                (float)signal.HighlightSide,
                signal.IsCardinalPrimary ? 1f : 0f,
                Mathf.Max(0f, glowStrength),
                Mathf.Max(0.05f, animationSpeed)));

            mat.SetVector(GuideStyleId, new Vector4(
                Mathf.Clamp(edgeThickness, 0.01f, 0.35f),
                Mathf.Clamp(edgeMargin, 0f, 0.2f),
                Mathf.Clamp(lineThicknessScale, 0.4f, 2.5f),
                Mathf.Clamp(aspect, 0.25f, 4f)));

            mat.SetColor(GuidePrimaryColorId, signal.PrimaryColor);
            mat.SetColor(GuideSecondaryColorId, signal.SecondaryColor);
            mat.SetColor(GuideWarningColorId, signal.WarningColor);
            mat.SetVector(GuideTimeId, new Vector4(
                signal.Time,
                signal.Time * Mathf.Max(0.05f, animationSpeed),
                0f,
                0f));
        }

        private static void ConfigureRawImage(UnityEngine.UI.RawImage image)
        {
            if (image == null)
            {
                return;
            }

            image.texture = Texture2D.whiteTexture;
            image.color = Color.white;
            image.raycastTarget = false;
            image.maskable = true;
        }

        private static void SetRawImageEnabled(UnityEngine.UI.RawImage image, bool active)
        {
            if (image != null && image.enabled != active)
            {
                image.enabled = active;
            }
        }

        private static Vector2 ResolveAnchorNormalized(CourseGuideScreenAnchor anchor)
        {
            switch (anchor)
            {
                case CourseGuideScreenAnchor.TopCenter:
                    return new Vector2(0.5f, 1f);
                case CourseGuideScreenAnchor.Center:
                    return new Vector2(0.5f, 0.5f);
                case CourseGuideScreenAnchor.BottomCenter:
                    return new Vector2(0.5f, 0f);
                case CourseGuideScreenAnchor.TopLeft:
                    return new Vector2(0f, 1f);
                case CourseGuideScreenAnchor.TopRight:
                    return new Vector2(1f, 1f);
                case CourseGuideScreenAnchor.BottomLeft:
                    return new Vector2(0f, 0f);
                case CourseGuideScreenAnchor.BottomRight:
                    return new Vector2(1f, 0f);
                default:
                    return new Vector2(0.5f, 1f);
            }
        }

        private static int ResolveUILayer()
        {
            int uiLayer = LayerMask.NameToLayer("UI");
            return uiLayer >= 0 ? uiLayer : 0;
        }
    }
}
