using UnityEngine;
using UnityEngine.UI;

// ヘルメットの中から見ている感じを出すため、画面全体にビネット（縁の暗さ）とバイザーの縁取りを重ねる。
// 起動時に専用のCanvas（Screen Space - Overlay）を自分の子に作るので、空のGameObjectにこのコンポーネントを付けるだけで使える。
// 描画順はHUD（Canvasの描画順0）より奥にしてあるので、HUDは暗くならない。
// 値は毎フレームマテリアルに書き込むので、再生中にInspectorで変えるとすぐ反映される。
public class HelmetVisorOverlay : MonoBehaviour {
	[Tooltip("描画に使うシェーダー（UI/AT_Miyata/HelmetVisorOverlay）。追加したときに自動で入る")]
	[SerializeField] private Shader _shader;
	[Tooltip("Canvasの描画順（大きいほど手前）。HUDのCanvas（0）より奥にして、HUDを暗くしない")]
	[SerializeField] private int _sortingOrder = -100;
	[Tooltip("全体の濃さ。0で何も重ねない（演出の確認用）")]
	[SerializeField, Range(0f, 1f)] private float _overallOpacity = 1f;

	[Header("ビネット（縁の暗さ）")]
	[Tooltip("暗くする色")]
	[SerializeField] private Color _vignetteColor = Color.black;
	[Tooltip("暗さの強さ")]
	[SerializeField, Range(0f, 1f)] private float _vignetteIntensity = 0.6f;
	[Tooltip("暗くなり始める位置（中心0～端1）。小さいほど内側から暗くなる")]
	[SerializeField, Range(0f, 1.5f)] private float _vignetteRadius = 0.75f;
	[Tooltip("暗くなり始めてから最も暗くなるまでの幅。大きいほどなだらか")]
	[SerializeField, Range(0.01f, 1.5f)] private float _vignetteSoftness = 0.6f;
	[Tooltip("左右の効きの強さ。1より小さいと左右は暗くなりにくい")]
	[SerializeField, Range(0.3f, 2f)] private float _vignetteHorizontalScale = 0.85f;
	[Tooltip("上下の効きの強さ。左右より大きくすると、上下が強く暗くなる（ヘルメットらしさが出る）")]
	[SerializeField, Range(0.3f, 2f)] private float _vignetteVerticalScale = 1.15f;

	[Header("バイザーの縁取り（ヘルメットのフレーム）")]
	[Tooltip("フレームの色。アルファがフレームの濃さ")]
	[SerializeField] private Color _frameColor = new Color(0.02f, 0.02f, 0.03f, 0.9f);
	[Tooltip("左右のフレームの太さ（画面の高さを1とした割合）")]
	[SerializeField, Range(0f, 0.3f)] private float _frameInsetHorizontal = 0.02f;
	[Tooltip("上下のフレームの太さ（画面の高さを1とした割合）")]
	[SerializeField, Range(0f, 0.3f)] private float _frameInsetVertical = 0.03f;
	[Tooltip("のぞき窓の角の丸み（画面の高さを1とした割合）。大きいほど四隅が大きく欠ける")]
	[SerializeField, Range(0f, 0.5f)] private float _frameCornerRadius = 0.35f;
	[Tooltip("フレームの境目のぼかし幅（画面の高さを1とした割合）")]
	[SerializeField, Range(0.001f, 0.2f)] private float _frameSoftness = 0.04f;

	[Header("縁の光（バイザーのふち）")]
	[Tooltip("のぞき窓の縁に沿って光る線の色。アルファが濃さ。0で消える")]
	[SerializeField] private Color _rimColor = new Color(0.4f, 0.85f, 1f, 0.25f);
	[Tooltip("光る線の太さ（画面の高さを1とした割合）")]
	[SerializeField, Range(0.001f, 0.05f)] private float _rimWidth = 0.006f;

	private static readonly int AspectId = Shader.PropertyToID("_Aspect");
	private static readonly int VignetteColorId = Shader.PropertyToID("_VignetteColor");
	private static readonly int VignetteIntensityId = Shader.PropertyToID("_VignetteIntensity");
	private static readonly int VignetteRadiusId = Shader.PropertyToID("_VignetteRadius");
	private static readonly int VignetteSoftnessId = Shader.PropertyToID("_VignetteSoftness");
	private static readonly int VignetteScaleId = Shader.PropertyToID("_VignetteScale");
	private static readonly int FrameColorId = Shader.PropertyToID("_FrameColor");
	private static readonly int FrameInsetId = Shader.PropertyToID("_FrameInset");
	private static readonly int FrameCornerRadiusId = Shader.PropertyToID("_FrameCornerRadius");
	private static readonly int FrameSoftnessId = Shader.PropertyToID("_FrameSoftness");
	private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
	private static readonly int RimWidthId = Shader.PropertyToID("_RimWidth");

	private const string ShaderName = "UI/AT_Miyata/HelmetVisorOverlay";

	private Material _material;
	private RawImage _image;

	private void Awake() {
		if (_shader == null) {
			_shader = Shader.Find(ShaderName);
		}
		if (_shader == null) {
			Debug.LogError($"[HelmetVisorOverlay] シェーダー {ShaderName} が見つかりません。Inspector の Shader に割り当ててください。", this);
			enabled = false;
			return;
		}

		_material = new Material(_shader);
		_material.hideFlags = HideFlags.DontSave;
		BuildCanvas();
		ApplyParameters();
	}

	private void LateUpdate() {
		ApplyParameters();
	}

	private void OnEnable() {
		if (_image != null) {
			_image.enabled = true;
		}
	}

	private void OnDisable() {
		if (_image != null) {
			_image.enabled = false;
		}
	}

	private void OnDestroy() {
		if (_material != null) {
			Destroy(_material);
		}
	}

	private void BuildCanvas() {
		var canvasObject = new GameObject("HelmetVisorOverlay_Canvas");
		canvasObject.transform.SetParent(transform, false);
		var canvas = canvasObject.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = _sortingOrder;

		var imageObject = new GameObject("Visor");
		imageObject.transform.SetParent(canvasObject.transform, false);
		var rect = imageObject.AddComponent<RectTransform>();
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;

		_image = imageObject.AddComponent<RawImage>();
		_image.material = _material;
		_image.raycastTarget = false;
	}

	private void ApplyParameters() {
		if (_material == null) {
			return;
		}

		float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
		_material.SetFloat(AspectId, aspect);

		_material.SetColor(VignetteColorId, _vignetteColor);
		_material.SetFloat(VignetteIntensityId, _vignetteIntensity);
		_material.SetFloat(VignetteRadiusId, _vignetteRadius);
		_material.SetFloat(VignetteSoftnessId, _vignetteSoftness);
		_material.SetVector(VignetteScaleId, new Vector4(_vignetteHorizontalScale, _vignetteVerticalScale, 0f, 0f));

		_material.SetColor(FrameColorId, _frameColor);
		_material.SetVector(FrameInsetId, new Vector4(_frameInsetHorizontal, _frameInsetVertical, 0f, 0f));
		_material.SetFloat(FrameCornerRadiusId, _frameCornerRadius);
		_material.SetFloat(FrameSoftnessId, _frameSoftness);

		_material.SetColor(RimColorId, _rimColor);
		_material.SetFloat(RimWidthId, _rimWidth);

		if (_image != null) {
			_image.color = new Color(1f, 1f, 1f, _overallOpacity);
		}
	}

#if UNITY_EDITOR
	// 追加したときにシェーダーを自動で探して入れる（ビルドに含めるため、参照として持たせる）
	private void Reset() {
		_shader = Shader.Find(ShaderName);
	}
#endif
}
