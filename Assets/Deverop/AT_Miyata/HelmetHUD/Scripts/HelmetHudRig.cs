using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// ヘルメットHUDの土台。HelmetHUD の Prefab の一番上に付ける。
/// 対象の Canvas を HUD 専用カメラ（透視投影）で RenderTexture に描き、
/// 画面全体の Overlay の Canvas に専用シェーダーで重ねる。
/// カメラ・重ねる Canvas は Prefab の中に置いてあり、ここではつなぐだけ。編集中（再生していないとき）も動く。
/// つないだ状態（Canvas の設定・Layer・RT）は保存しない。保存の直前に外し、保存の後につなぎ直す（HelmetHudSaveGuard）。
/// コンポーネントを OFF にすると、Canvas の設定を元に戻して今までの表示になる（見比べ用）。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class HelmetHudRig : MonoBehaviour, IHelmetHudSaveRestorable
{
    /// <summary>つなぐ前の Canvas の設定（外すときに戻す）</summary>
    private struct CanvasState
    {
        public Canvas Canvas;
        public RenderMode RenderMode;
        public Camera WorldCamera;
        public float PlaneDistance;
    }

    /// <summary>つなぐ前の Layer（外すときに戻す）</summary>
    private struct LayerState
    {
        public GameObject Target;
        public int Layer;
    }

    [Header("対象")]
    [Tooltip("HUD 専用カメラで描く Canvas（一番上の Canvas）。動いているあいだだけ Screen Space - Camera に切り替える")]
    [SerializeField] private Canvas[] _targets = new Canvas[0];

    [Tooltip("HUD 専用の Layer の名前（ProjectSettings の Tags and Layers で付けたもの）")]
    [SerializeField] private string _hudLayerName = "HelmetHUD";

    [Header("HUD 専用カメラ")]
    [Tooltip("HUD 専用カメラ（この Prefab の中のもの）。保存されるときは OFF")]
    [SerializeField] private Camera _hudCamera = null;

    [Tooltip("HUD 専用カメラで使う Renderer の名前（PC_RPAsset の Renderer List から探す）。見つからないときは既定の Renderer で描く")]
    [SerializeField] private string _rendererName = "HelmetHud_Renderer";

    [Tooltip("HUD 専用カメラの縦の画角（度）。パネルを傾けたときの遠近の強さが変わる。傾けていなければ見た目は変わらない")]
    [Range(10f, 90f)]
    [SerializeField] private float _fieldOfView = 30f;

    [Tooltip("カメラから Canvas までの距離")]
    [Min(0.5f)]
    [SerializeField] private float _planeDistance = 10f;

    [Tooltip("HUD 専用カメラを置く場所（ワールド座標）。景色が映らないよう、コースから遠く離れた場所にする")]
    [SerializeField] private Vector3 _cameraPosition = new Vector3(0f, -10000f, 0f);

    [Header("画面への重ね方")]
    [Tooltip("RenderTexture を画面に重ねる Overlay の Canvas（この Prefab の中のもの）。保存されるときは OFF")]
    [SerializeField] private Canvas _compositeCanvas = null;

    [Tooltip("RenderTexture を映す RawImage（上の Canvas の子）")]
    [SerializeField] private RawImage _compositeImage = null;

    [Tooltip("RenderTexture を画面に重ねるシェーダー（HelmetHud/Composite）")]
    [SerializeField] private Shader _compositeShader = null;

    [Tooltip("重ねる Overlay の Canvas の描画順。PauseMenu（200）より小さくする")]
    [SerializeField] private int _sortingOrder = 0;

    [Tooltip("HUD 全体の色と濃さ（白・不透明でそのまま）")]
    [SerializeField] private Color _tint = Color.white;

    private readonly List<CanvasState> _canvasStates = new List<CanvasState>();
    private readonly List<LayerState> _layerStates = new List<LayerState>();

    private RenderTexture _renderTexture;
    private Material _compositeMaterial;
    private int _hudLayer = -1;
    private bool _attached;

    private static readonly int ColorId = Shader.PropertyToID("_Color");

    /// <summary>HUD を描いている RenderTexture（後で全体の加工に使う）</summary>
    public RenderTexture RenderTexture => _renderTexture;

    /// <summary>HUD 専用カメラ</summary>
    public Camera HudCamera => _hudCamera;

    /// <summary>RT を画面に重ねているマテリアル（つないでいないときは null）。HUD 全体の加工（起動アニメなど）の値を入れる</summary>
    public Material CompositeMaterial => _attached ? _compositeMaterial : null;

    /// <summary>HUD 専用カメラで描く Canvas</summary>
    public IReadOnlyList<Canvas> Targets => _targets;

    private void Reset()
    {
        _compositeShader = Shader.Find("HelmetHud/Composite");
    }

    private void OnEnable()
    {
        HelmetHudSaveGuard.Register(this);
        Attach();
    }

    private void OnDisable()
    {
        HelmetHudSaveGuard.Unregister(this);
        Detach();
    }

    void IHelmetHudSaveRestorable.BeforeSave()
    {
        Detach();
    }

    void IHelmetHudSaveRestorable.AfterSave()
    {
        Attach();
    }

    private void LateUpdate()
    {
        if (!_attached)
        {
            return;
        }

        // 画面の大きさが変わったら作り直す
        Vector2Int size = GetScreenSize();
        if (_renderTexture == null || _renderTexture.width != size.x || _renderTexture.height != size.y)
        {
            CreateRenderTexture(size);
            _hudCamera.targetTexture = _renderTexture;
            _compositeImage.texture = _renderTexture;
        }

        // Inspector で変えた値を反映する
        _hudCamera.fieldOfView = _fieldOfView;
        _hudCamera.farClipPlane = _planeDistance * 4f + 10f;
        _hudCamera.transform.SetPositionAndRotation(_cameraPosition, Quaternion.identity);
        _compositeCanvas.sortingOrder = _sortingOrder;
        _compositeMaterial.SetColor(ColorId, _tint);
        for (int i = 0; i < _canvasStates.Count; i++)
        {
            if (_canvasStates[i].Canvas != null)
            {
                _canvasStates[i].Canvas.planeDistance = _planeDistance;
            }
        }
    }

    /// <summary>カメラ・RT・重ねる Canvas・対象の Canvas をつなぐ</summary>
    private void Attach()
    {
        if (_attached || !CanAttach())
        {
            return;
        }

        CreateRenderTexture(GetScreenSize());
        ConfigureHudCamera();
        ConfigureComposite();
        AttachTargets();
        _attached = true;
    }

    /// <summary>つないだものをすべて外し、保存されている状態（カメラ・重ねる Canvas は OFF、対象の Canvas は元の設定）に戻す</summary>
    private void Detach()
    {
        if (!_attached)
        {
            return;
        }
        _attached = false;

        DetachTargets();
        if (_hudCamera != null)
        {
            _hudCamera.targetTexture = null;
            _hudCamera.enabled = false;
        }
        if (_compositeImage != null)
        {
            _compositeImage.texture = null;
            _compositeImage.material = null;
        }
        if (_compositeCanvas != null)
        {
            _compositeCanvas.enabled = false;
        }
        DestroySafely(_compositeMaterial);
        _compositeMaterial = null;
        ReleaseRenderTexture();
    }

    private bool CanAttach()
    {
        _hudLayer = LayerMask.NameToLayer(_hudLayerName);
        if (_hudLayer < 0)
        {
            Debug.LogWarning($"[HelmetHudRig] Layer「{_hudLayerName}」がありません。ProjectSettings の Tags and Layers を確認してください。", this);
            return false;
        }
        if (_compositeShader == null)
        {
            Debug.LogWarning("[HelmetHudRig] Composite Shader が入っていません。", this);
            return false;
        }
        if (_hudCamera == null || _compositeCanvas == null || _compositeImage == null)
        {
            Debug.LogWarning("[HelmetHudRig] Hud Camera・Composite Canvas・Composite Image のどれかが入っていません。HelmetHUD の Prefab を使ってください。", this);
            return false;
        }
        return true;
    }

    /// <summary>今の画面（編集中は Game ビュー）の大きさ</summary>
    private static Vector2Int GetScreenSize()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            Vector2 gameView = UnityEditor.Handles.GetMainGameViewSize();
            return new Vector2Int(Mathf.Max(1, (int)gameView.x), Mathf.Max(1, (int)gameView.y));
        }
#endif
        return new Vector2Int(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height));
    }

    /// <summary>画面と同じ大きさの RenderTexture を作る（あれば作り直す）。保存しない</summary>
    private void CreateRenderTexture(Vector2Int size)
    {
        ReleaseRenderTexture();

        // リニアの色空間で Overlay と同じブレンドになるよう sRGB にする。Mask 用にステンシル付きの深度を持たせる
        _renderTexture = new RenderTexture(size.x, size.y, GraphicsFormat.R8G8B8A8_SRGB, GraphicsFormat.D24_UNorm_S8_UInt);
        _renderTexture.name = "HelmetHud_RT";
        _renderTexture.hideFlags = HideFlags.HideAndDontSave;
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

    /// <summary>HUD の Layer だけを映す、透視投影のカメラにする</summary>
    private void ConfigureHudCamera()
    {
        _hudCamera.transform.SetPositionAndRotation(_cameraPosition, Quaternion.identity);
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

        _hudCamera.enabled = true;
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

    /// <summary>RenderTexture を画面全体に重ねる Overlay の Canvas を ON にする</summary>
    private void ConfigureComposite()
    {
        _compositeMaterial = new Material(_compositeShader);
        _compositeMaterial.name = "HelmetHud_Composite (実行時)";
        _compositeMaterial.hideFlags = HideFlags.HideAndDontSave;
        _compositeMaterial.SetColor(ColorId, _tint);

        _compositeImage.raycastTarget = false;
        _compositeImage.material = _compositeMaterial;
        _compositeImage.texture = _renderTexture;

        _compositeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _compositeCanvas.sortingOrder = _sortingOrder;
        _compositeCanvas.enabled = true;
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

            // すでにつないだ状態のまま残っていたとき（再生の開始・終了をまたいだときなど）は、元を Overlay とみなす
            bool leftAttached = canvas.renderMode == RenderMode.ScreenSpaceCamera && canvas.worldCamera == _hudCamera;
            _canvasStates.Add(new CanvasState
            {
                Canvas = canvas,
                RenderMode = leftAttached ? RenderMode.ScreenSpaceOverlay : canvas.renderMode,
                WorldCamera = leftAttached ? null : canvas.worldCamera,
                PlaneDistance = leftAttached ? 100f : canvas.planeDistance,
            });

            // 子も含めて HUD の Layer にする（カメラの Culling Mask で HUD だけを映すため）
            // すでに HUD の Layer になっているものは、元を UI の Layer とみなす
            int uiLayer = LayerMask.NameToLayer("UI");
            Transform[] children = canvas.GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < children.Length; j++)
            {
                GameObject child = children[j].gameObject;
                int original = child.layer == _hudLayer && uiLayer >= 0 ? uiLayer : child.layer;
                _layerStates.Add(new LayerState { Target = child, Layer = original });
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
