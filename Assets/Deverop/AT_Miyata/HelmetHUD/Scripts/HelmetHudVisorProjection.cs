using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// HUD をバイザーの内側の曲面に映したように見せる。
// 指定した Canvas（RaceHUD など）を再生中だけ Screen Space - Camera に切り替え、HUD 専用のカメラで RenderTexture に描く。
// その画像を、専用の Overlay の Canvas に曲げて貼る。外の景色用のエフェクト（#2 歪み・#3 色収差など）はかからず、壁にもめり込まない。
// HUD 専用のカメラは HelmetHud_Renderer（Renderer Feature なし）で描くので、画面全体のエフェクト（ノイズ・集中線など）もかからない。
//   ※ HelmetHud_Renderer を、使っている URP Asset（PC_RPAsset）の Renderer List に入れておく必要がある。
// HUD の Canvas は専用の Layer に移し、ほかのカメラには映らないようにする。止めると元に戻す。Prefab は変えない。
// 値は毎フレームマテリアルに書き込むので、再生中に Inspector で変えるとすぐ反映される。
public class HelmetHudVisorProjection : MonoBehaviour {
	[Tooltip("描画に使うシェーダー（UI/AT_Miyata/HelmetHudVisorProjection）。追加したときに自動で入る")]
	[SerializeField] private Shader _shader;
	[Tooltip("バイザーに映す Canvas の一覧（RaceHUD など）。Screen Space - Overlay のものを入れる")]
	[SerializeField] private List<Canvas> _targets = new List<Canvas>();
	[Tooltip("曲げた HUD を貼る Canvas の描画順（大きいほど手前）。HelmetVisorReflection（-90）より手前、ポーズメニュー（200）より奥にする")]
	[SerializeField] private int _sortingOrder = -50;

	[Header("HUD 専用のカメラ")]
	[Tooltip("HUD を移す Layer の番号。ほかで使っていない番号にする（初期値 31）。再生開始時に反映し、再生中に変えても効かない")]
	[SerializeField, Range(0, 31)] private int _hudLayer = 31;
	[Tooltip("HUD 専用のカメラで使う Renderer の名前。URP Asset の Renderer List から探す。見つからなければ通常の Renderer で描く（画面全体のエフェクトが HUD にもかかる）")]
	[SerializeField] private string _rendererName = "HelmetHud_Renderer";
	[Tooltip("HUD を描く画像の解像度（画面の何倍か）。曲げたときに文字がぼやけるなら上げる")]
	[SerializeField, Range(0.5f, 2f)] private float _resolutionScale = 1f;

	[Header("曲がり方")]
	[Tooltip("横の曲がり。大きいほど左右の端の HUD が縮み、回り込んで見える。0 で曲がらない")]
	[SerializeField, Range(0f, 1f)] private float _curveX = 0.12f;
	[Tooltip("縦の曲がり。大きいほど上下の端の HUD が縮む。0 で曲がらない")]
	[SerializeField, Range(0f, 1f)] private float _curveY = 0.06f;
	[Tooltip("左右の端ほど縦にも縮める量。横の表示が奥へ向いて見える。0 で使わない")]
	[SerializeField, Range(0f, 0.5f)] private float _sideShrink = 0.08f;
	[Tooltip("HUD 全体の大きさ。1 で画面いっぱい。1 より小さいと内側に寄る")]
	[SerializeField, Range(0.5f, 1.5f)] private float _scale = 1f;

	[Header("見え方")]
	[Tooltip("画面の端ほど HUD を薄くする量。0 で薄くしない")]
	[SerializeField, Range(0f, 1f)] private float _edgeFade = 0.25f;
	[Tooltip("HUD 全体の濃さ")]
	[SerializeField, Range(0f, 1f)] private float _opacity = 1f;

	private class TargetState {
		public Canvas Canvas;
		public RenderMode RenderMode;
		public Camera WorldCamera;
		public float PlaneDistance;
		public List<KeyValuePair<GameObject, int>> Layers;
	}

	private static readonly int CurveXId = Shader.PropertyToID("_CurveX");
	private static readonly int CurveYId = Shader.PropertyToID("_CurveY");
	private static readonly int SideShrinkId = Shader.PropertyToID("_SideShrink");
	private static readonly int ScaleId = Shader.PropertyToID("_Scale");
	private static readonly int EdgeFadeId = Shader.PropertyToID("_EdgeFade");

	private const string ShaderName = "UI/AT_Miyata/HelmetHudVisorProjection";
	// HUD 専用のカメラを置く場所。ほかのカメラに HUD が映り込まないよう、遠くに置く
	private static readonly Vector3 HudCameraPosition = new Vector3(0f, -1000f, 0f);
	// HUD 専用のカメラの大きさ。小さすぎると座標の精度で HUD が震えるので、大きめにする
	private const float HudCameraSize = 50f;
	private const float HudPlaneDistance = 10f;

	private Material _material;
	private Camera _hudCamera;
	private RenderTexture _renderTexture;
	private RawImage _image;
	private readonly List<TargetState> _states = new List<TargetState>();
	private readonly List<Camera> _maskedCameras = new List<Camera>();
	private Camera[] _cameraBuffer = new Camera[8];

	private void Awake() {
		if (_shader == null) {
			_shader = Shader.Find(ShaderName);
		}
		if (_shader == null) {
			Debug.LogError($"[HelmetHudVisorProjection] シェーダー {ShaderName} が見つかりません。Inspector の Shader に割り当ててください。", this);
			enabled = false;
			return;
		}

		_material = new Material(_shader);
		_material.hideFlags = HideFlags.DontSave;
		BuildHudCamera();
		BuildCanvas();
	}

	private void OnEnable() {
		if (_material == null) {
			return;
		}
		UpdateRenderTexture();
		CaptureTargets();
		_hudCamera.enabled = true;
		_image.enabled = true;
		ExcludeHudLayerFromOtherCameras();
		ApplyParameters();
	}

	private void OnDisable() {
		RestoreTargets();
		RestoreOtherCameras();
		if (_hudCamera != null) {
			_hudCamera.enabled = false;
		}
		if (_image != null) {
			_image.enabled = false;
		}
	}

	private void OnDestroy() {
		if (_material != null) {
			Destroy(_material);
		}
		ReleaseRenderTexture();
	}

	private void LateUpdate() {
		UpdateRenderTexture();
		ExcludeHudLayerFromOtherCameras();
		ApplyParameters();
	}

	private void BuildHudCamera() {
		var cameraObject = new GameObject("HelmetHudVisorProjection_Camera");
		cameraObject.transform.SetParent(transform, false);
		cameraObject.transform.SetPositionAndRotation(HudCameraPosition, Quaternion.identity);

		_hudCamera = cameraObject.AddComponent<Camera>();
		_hudCamera.enabled = false;
		_hudCamera.orthographic = true;
		_hudCamera.orthographicSize = HudCameraSize;
		_hudCamera.nearClipPlane = 1f;
		_hudCamera.farClipPlane = HudPlaneDistance * 2f;
		_hudCamera.clearFlags = CameraClearFlags.SolidColor;
		_hudCamera.backgroundColor = Color.clear;
		_hudCamera.cullingMask = 1 << _hudLayer;
		_hudCamera.allowHDR = false;
		_hudCamera.allowMSAA = false;
		_hudCamera.useOcclusionCulling = false;
		// メインのカメラより先に描く（どちらでも結果は同じだが、同じフレームの HUD を使うため）
		var mainCamera = Camera.main;
		_hudCamera.depth = mainCamera != null ? mainCamera.depth - 1f : -10f;

		var cameraData = _hudCamera.GetUniversalAdditionalCameraData();
		cameraData.renderType = CameraRenderType.Base;
		cameraData.renderPostProcessing = false;
		cameraData.requiresDepthTexture = false;
		cameraData.requiresColorTexture = false;
		cameraData.renderShadows = false;
		cameraData.antialiasing = AntialiasingMode.None;

		int rendererIndex = FindRendererIndex(_rendererName);
		if (rendererIndex >= 0) {
			cameraData.SetRenderer(rendererIndex);
		} else {
			Debug.LogWarning($"[HelmetHudVisorProjection] Renderer「{_rendererName}」が URP Asset の Renderer List にありません。通常の Renderer で描くので、画面全体のエフェクトが HUD にもかかります。", this);
		}
	}

	private static int FindRendererIndex(string rendererName) {
		var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
		if (asset == null || string.IsNullOrEmpty(rendererName)) {
			return -1;
		}
		var list = asset.rendererDataList;
		for (int i = 0; i < list.Length; i++) {
			if (list[i] != null && list[i].name == rendererName) {
				return i;
			}
		}
		return -1;
	}

	private void BuildCanvas() {
		var canvasObject = new GameObject("HelmetHudVisorProjection_Canvas");
		canvasObject.transform.SetParent(transform, false);
		var canvas = canvasObject.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = _sortingOrder;

		var imageObject = new GameObject("Hud");
		imageObject.transform.SetParent(canvasObject.transform, false);
		var rect = imageObject.AddComponent<RectTransform>();
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;

		_image = imageObject.AddComponent<RawImage>();
		_image.material = _material;
		_image.raycastTarget = false;
		_image.enabled = false;
	}

	// 画面の大きさが変わったら描き先の画像を作り直す
	private void UpdateRenderTexture() {
		int width = Mathf.Max(1, Mathf.RoundToInt(Screen.width * _resolutionScale));
		int height = Mathf.Max(1, Mathf.RoundToInt(Screen.height * _resolutionScale));
		if (_renderTexture != null && _renderTexture.width == width && _renderTexture.height == height) {
			return;
		}

		ReleaseRenderTexture();
		// 深度 24 は UI の Mask（ステンシル）に必要
		_renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
		_renderTexture.name = "HelmetHudVisorProjection_RT";
		_renderTexture.filterMode = FilterMode.Bilinear;
		_renderTexture.Create();
		_hudCamera.targetTexture = _renderTexture;
		_image.texture = _renderTexture;
	}

	private void ReleaseRenderTexture() {
		if (_renderTexture == null) {
			return;
		}
		if (_hudCamera != null) {
			_hudCamera.targetTexture = null;
		}
		_renderTexture.Release();
		Destroy(_renderTexture);
		_renderTexture = null;
	}

	// Canvas を HUD 専用のカメラで描くように切り替える（元の状態は覚えておく）
	private void CaptureTargets() {
		_states.Clear();
		foreach (var canvas in _targets) {
			if (canvas == null) {
				continue;
			}
			if (!canvas.isRootCanvas) {
				Debug.LogWarning($"[HelmetHudVisorProjection] {canvas.name} は一番上の Canvas ではないので使えません。", canvas);
				continue;
			}

			var state = new TargetState {
				Canvas = canvas,
				RenderMode = canvas.renderMode,
				WorldCamera = canvas.worldCamera,
				PlaneDistance = canvas.planeDistance,
				Layers = new List<KeyValuePair<GameObject, int>>(),
			};
			foreach (var child in canvas.GetComponentsInChildren<Transform>(true)) {
				state.Layers.Add(new KeyValuePair<GameObject, int>(child.gameObject, child.gameObject.layer));
				child.gameObject.layer = _hudLayer;
			}
			canvas.renderMode = RenderMode.ScreenSpaceCamera;
			canvas.worldCamera = _hudCamera;
			canvas.planeDistance = HudPlaneDistance;
			_states.Add(state);
		}
	}

	private void RestoreTargets() {
		foreach (var state in _states) {
			if (state.Canvas == null) {
				continue;
			}
			state.Canvas.renderMode = state.RenderMode;
			state.Canvas.worldCamera = state.WorldCamera;
			state.Canvas.planeDistance = state.PlaneDistance;
			foreach (var pair in state.Layers) {
				if (pair.Key != null) {
					pair.Key.layer = pair.Value;
				}
			}
		}
		_states.Clear();
	}

	// ほかのカメラに HUD の Layer を映さない。後から作られたカメラにも効くよう、毎フレーム確かめる
	private void ExcludeHudLayerFromOtherCameras() {
		int count = Camera.allCamerasCount;
		if (_cameraBuffer.Length < count) {
			_cameraBuffer = new Camera[count * 2];
		}
		Camera.GetAllCameras(_cameraBuffer);

		int bit = 1 << _hudLayer;
		for (int i = 0; i < count; i++) {
			var other = _cameraBuffer[i];
			if (other == null || other == _hudCamera || (other.cullingMask & bit) == 0) {
				continue;
			}
			other.cullingMask &= ~bit;
			if (!_maskedCameras.Contains(other)) {
				_maskedCameras.Add(other);
			}
		}
		System.Array.Clear(_cameraBuffer, 0, count);
	}

	private void RestoreOtherCameras() {
		int bit = 1 << _hudLayer;
		foreach (var other in _maskedCameras) {
			if (other != null) {
				other.cullingMask |= bit;
			}
		}
		_maskedCameras.Clear();
	}

	private void ApplyParameters() {
		if (_material == null) {
			return;
		}
		_material.SetFloat(CurveXId, _curveX);
		_material.SetFloat(CurveYId, _curveY);
		_material.SetFloat(SideShrinkId, _sideShrink);
		_material.SetFloat(ScaleId, _scale);
		_material.SetFloat(EdgeFadeId, _edgeFade);
		if (_image != null) {
			_image.color = new Color(1f, 1f, 1f, _opacity);
		}
	}

#if UNITY_EDITOR
	// 追加したときにシェーダーを自動で探して入れる（ビルドに含めるため、参照として持たせる）
	private void Reset() {
		_shader = Shader.Find(ShaderName);
	}
#endif
}
