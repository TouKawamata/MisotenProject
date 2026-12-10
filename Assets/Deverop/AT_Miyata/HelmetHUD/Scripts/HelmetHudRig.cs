using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// ヘルメットHUDの土台。
/// 対象の Canvas を HUD 専用カメラ（透視投影）で RenderTexture に描き、
/// 画面全体の Overlay の Canvas に専用シェーダーで重ねる。
/// コンポーネントを OFF にすると、Canvas の設定を元に戻して今までの表示になる（見比べ用）。
/// </summary>
[DisallowMultipleComponent]
public class HelmetHudRig : MonoBehaviour
{
    /// <summary>切り替える前の Canvas の設定（OFF にしたときに戻す）</summary>
    private struct CanvasState
    {
        public Canvas Canvas;
        public RenderMode RenderMode;
        public Camera WorldCamera;
        public float PlaneDistance;
    }

    /// <summary>切り替える前の Layer（OFF にしたときに戻す）</summary>
    private struct LayerState
    {
        public GameObject Target;
        public int Layer;
    }

    [Header("対象")]
    [Tooltip("HUD 専用カメラで描く Canvas（一番上の Canvas）。再生中だけ Screen Space - Camera に切り替える")]
    [SerializeField] private Canvas[] _targets = new Canvas[0];

    [Tooltip("HUD 専用の Layer の名前（ProjectSettings の Tags and Layers で付けたもの）")]
    [SerializeField] private string _hudLayerName = "HelmetHUD";

    [Header("HUD 専用カメラ")]
    [Tooltip("HUD 専用カメラで使う Renderer の名前（PC_RPAsset の Renderer List から探す）。見つからないときは既定の Renderer で描く")]
    [SerializeField] private string _rendererName = "HelmetHud_Renderer";

    [Tooltip("HUD 専用カメラの縦の画角（度）。パネルを傾けたときの遠近の強さが変わる。傾けていなければ見た目は変わらない")]
    [Range(10f, 90f)]
    [SerializeField] private float _fieldOfView = 30f;

    [Tooltip("カメラから Canvas までの距離")]
    [Min(0.5f)]
    [SerializeField] private float _planeDistance = 10f;

    [Tooltip("HUD 専用カメラを置く場所。景色が映らないよう、コースから遠く離れた場所にする")]
    [SerializeField] private Vector3 _cameraPosition = new Vector3(0f, -10000f, 0f);

    [Header("画面への重ね方")]
    [Tooltip("RenderTexture を画面に重ねるシェーダー（HelmetHud/Composite）")]
    [SerializeField] private Shader _compositeShader = null;

    [Tooltip("重ねる Overlay の Canvas の描画順。PauseMenu（200）より小さくする")]
    [SerializeField] private int _sortingOrder = 0;

    [Tooltip("HUD 全体の色と濃さ（白・不透明でそのまま）")]
    [SerializeField] private Color _tint = Color.white;

    private readonly List<CanvasState> _canvasStates = new List<CanvasState>();
    private readonly List<LayerState> _layerStates = new List<LayerState>();

    private Camera _hudCamera;
    private RenderTexture _renderTexture;
    private Canvas _compositeCanvas;
    private RawImage _compositeImage;
    private Material _compositeMaterial;
    private int _hudLayer = -1;

    private static readonly int ColorId = Shader.PropertyToID("_Color");

    /// <summary>HUD を描いている RenderTexture（後で全体の加工に使う）</summary>
    public RenderTexture RenderTexture => _renderTexture;

    /// <summary>HUD 専用カメラ</summary>
    public Camera HudCamera => _hudCamera;

    private void Reset()
    {
        _compositeShader = Shader.Find("HelmetHud/Composite");
    }

    private void OnEnable()
    {
        _hudLayer = LayerMask.NameToLayer(_hudLayerName);
        if (_hudLayer < 0)
        {
            Debug.LogWarning($"[HelmetHudRig] Layer「{_hudLayerName}」がありません。ProjectSettings の Tags and Layers を確認してください。", this);
            enabled = false;
            return;
        }
        if (_compositeShader == null)
        {
            Debug.LogWarning("[HelmetHudRig] Composite Shader が入っていません。", this);
            enabled = false;
            return;
        }

        CreateRenderTexture();
        CreateHudCamera();
        CreateComposite();
        AttachTargets();
    }

    private void OnDisable()
    {
        DetachTargets();
        DestroySafely(_compositeCanvas != null ? _compositeCanvas.gameObject : null);
        DestroySafely(_hudCamera != null ? _hudCamera.gameObject : null);
        DestroySafely(_compositeMaterial);
        ReleaseRenderTexture();

        _compositeCanvas = null;
        _compositeImage = null;
        _compositeMaterial = null;
        _hudCamera = null;
    }

    private void LateUpdate()
    {
        // 画面の大きさが変わったら作り直す
        if (_renderTexture == null || _renderTexture.width != Screen.width || _renderTexture.height != Screen.height)
        {
            CreateRenderTexture();
            if (_hudCamera != null)
            {
                _hudCamera.targetTexture = _renderTexture;
            }
            if (_compositeImage != null)
            {
                _compositeImage.texture = _renderTexture;
            }
        }

        // 再生中に Inspector で変えた値を反映する
        if (_hudCamera != null)
        {
            _hudCamera.fieldOfView = _fieldOfView;
            _hudCamera.transform.SetPositionAndRotation(_cameraPosition, Quaternion.identity);
        }
        if (_compositeCanvas != null)
        {
            _compositeCanvas.sortingOrder = _sortingOrder;
        }
        if (_compositeMaterial != null)
        {
            _compositeMaterial.SetColor(ColorId, _tint);
        }
        for (int i = 0; i < _canvasStates.Count; i++)
        {
            if (_canvasStates[i].Canvas != null)
            {
                _canvasStates[i].Canvas.planeDistance = _planeDistance;
            }
        }
    }

    /// <summary>画面と同じ大きさの RenderTexture を作る（あれば作り直す）</summary>
    private void CreateRenderTexture()
    {
        ReleaseRenderTexture();

        int width = Mathf.Max(1, Screen.width);
        int height = Mathf.Max(1, Screen.height);

        // リニアの色空間で Overlay と同じブレンドになるよう sRGB にする。Mask 用にステンシル付きの深度を持たせる
        _renderTexture = new RenderTexture(width, height, GraphicsFormat.R8G8B8A8_SRGB, GraphicsFormat.D24_UNorm_S8_UInt);
        _renderTexture.name = "HelmetHud_RT";
        _renderTexture.Create();
    }

    private void ReleaseRenderTexture()
    {
        if (_renderTexture == null)
        {
            return;
        }
        if (_hudCamera != null && _hudCamera.targetTexture == _renderTexture)
        {
            _hudCamera.targetTexture = null;
        }
        _renderTexture.Release();
        DestroySafely(_renderTexture);
        _renderTexture = null;
    }

    /// <summary>HUD の Layer だけを映す、透視投影のカメラを作る</summary>
    private void CreateHudCamera()
    {
        GameObject cameraObject = new GameObject("HelmetHud_Camera");
        cameraObject.transform.SetParent(transform, false);
        cameraObject.transform.SetPositionAndRotation(_cameraPosition, Quaternion.identity);

        _hudCamera = cameraObject.AddComponent<Camera>();
        _hudCamera.clearFlags = CameraClearFlags.SolidColor;
        _hudCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _hudCamera.cullingMask = 1 << _hudLayer;
        _hudCamera.orthographic = false;
        _hudCamera.fieldOfView = _fieldOfView;
        _hudCamera.nearClipPlane = 0.1f;
        _hudCamera.farClipPlane = _planeDistance * 4f + 10f;
        _hudCamera.allowHDR = false;
        _hudCamera.allowMSAA = false;
        _hudCamera.useOcclusionCulling = false;
        _hudCamera.targetTexture = _renderTexture;

        UniversalAdditionalCameraData cameraData = _hudCamera.GetUniversalAdditionalCameraData();
        cameraData.renderType = CameraRenderType.Base;
        cameraData.renderPostProcessing = false;
        cameraData.renderShadows = false;
        cameraData.antialiasing = AntialiasingMode.None;
        cameraData.requiresColorOption = CameraOverrideOption.Off;
        cameraData.requiresDepthOption = CameraOverrideOption.Off;

        int rendererIndex = FindRendererIndex();
        if (rendererIndex >= 0)
        {
            cameraData.SetRenderer(rendererIndex);
        }
        else
        {
            Debug.LogWarning($"[HelmetHudRig] Renderer「{_rendererName}」が PC_RPAsset の Renderer List にありません。既定の Renderer で描くので、Full Screen Pass などが HUD にもかかります。", this);
        }
    }

    /// <summary>今の URP アセットの Renderer List から、名前で Renderer の番号を探す。なければ -1</summary>
    private int FindRendererIndex()
    {
        UniversalRenderPipelineAsset asset = UniversalRenderPipeline.asset;
        if (asset == null)
        {
            return -1;
        }
        System.ReadOnlySpan<ScriptableRendererData> list = asset.rendererDataList;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i] != null && list[i].name == _rendererName)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>RenderTexture を画面全体に重ねる Overlay の Canvas を作る</summary>
    private void CreateComposite()
    {
        GameObject canvasObject = new GameObject("HelmetHud_Composite");
        canvasObject.transform.SetParent(transform, false);
        canvasObject.layer = LayerMask.NameToLayer("UI");

        _compositeCanvas = canvasObject.AddComponent<Canvas>();
        _compositeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _compositeCanvas.sortingOrder = _sortingOrder;

        GameObject imageObject = new GameObject("HelmetHud_Image");
        imageObject.layer = canvasObject.layer;
        imageObject.transform.SetParent(canvasObject.transform, false);

        RectTransform rect = imageObject.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        _compositeMaterial = new Material(_compositeShader);
        _compositeMaterial.name = "HelmetHud_Composite (実行時)";
        _compositeMaterial.SetColor(ColorId, _tint);

        _compositeImage = imageObject.AddComponent<RawImage>();
        _compositeImage.raycastTarget = false;
        _compositeImage.material = _compositeMaterial;
        _compositeImage.texture = _renderTexture;
    }

    /// <summary>対象の Canvas を HUD 専用カメラで描くように切り替える</summary>
    private void AttachTargets()
    {
        _canvasStates.Clear();
        _layerStates.Clear();

        for (int i = 0; i < _targets.Length; i++)
        {
            Canvas canvas = _targets[i];
            if (canvas == null)
            {
                continue;
            }
            if (!canvas.isRootCanvas)
            {
                Debug.LogWarning($"[HelmetHudRig] {canvas.name} は一番上の Canvas ではないので切り替えません。", canvas);
                continue;
            }

            _canvasStates.Add(new CanvasState
            {
                Canvas = canvas,
                RenderMode = canvas.renderMode,
                WorldCamera = canvas.worldCamera,
                PlaneDistance = canvas.planeDistance,
            });

            // 子も含めて HUD の Layer にする（カメラの Culling Mask で HUD だけを映すため）
            Transform[] children = canvas.GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < children.Length; j++)
            {
                GameObject child = children[j].gameObject;
                _layerStates.Add(new LayerState { Target = child, Layer = child.layer });
                child.layer = _hudLayer;
            }

            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _hudCamera;
            canvas.planeDistance = _planeDistance;
        }
    }

    /// <summary>対象の Canvas を元の設定に戻す</summary>
    private void DetachTargets()
    {
        for (int i = 0; i < _canvasStates.Count; i++)
        {
            CanvasState state = _canvasStates[i];
            if (state.Canvas == null)
            {
                continue;
            }
            state.Canvas.renderMode = state.RenderMode;
            state.Canvas.worldCamera = state.WorldCamera;
            state.Canvas.planeDistance = state.PlaneDistance;
        }
        for (int i = 0; i < _layerStates.Count; i++)
        {
            if (_layerStates[i].Target != null)
            {
                _layerStates[i].Target.layer = _layerStates[i].Layer;
            }
        }
        _canvasStates.Clear();
        _layerStates.Clear();
    }

    private static void DestroySafely(Object target)
    {
        if (target == null)
        {
            return;
        }
        if (Application.isPlaying)
        {
            Destroy(target);
        }
        else
        {
            DestroyImmediate(target);
        }
    }
}
