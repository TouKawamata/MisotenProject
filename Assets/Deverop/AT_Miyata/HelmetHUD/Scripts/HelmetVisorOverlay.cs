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

	// のぞき窓の形
	public enum VisorShape {
		[InspectorName("角の丸い四角")] RoundedBox,
		[InspectorName("キャラの形")] Character,
	}

	[Header("バイザーの縁取り（ヘルメットのフレーム）")]
	[Tooltip("のぞき窓の形。角の丸い四角は「太さ」「角の丸み」、キャラの形は下の「キャラの形」の値で決まる")]
	[SerializeField] private VisorShape _shape = VisorShape.Character;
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

	[Header("キャラの形（画面の高さを1、中心を0とした値。上が＋。16:9 だと画面の左右の端は ±0.89）")]
	[Tooltip("上の真ん中のV字の先端の高さ。小さいほど深く食い込む（画面の一番上は 0.5）")]
	[SerializeField, Range(-0.5f, 1f)] private float _shapeTopTipHeight = 0.32f;
	[Tooltip("左右の上の角の高さ。Vの先端より高いほど、上の辺が斜めになる")]
	[SerializeField, Range(-0.5f, 1.5f)] private float _shapeTopCornerHeight = 0.64f;
	[Tooltip("横の辺の位置（中心からの距離）")]
	[SerializeField, Range(0f, 1.5f)] private float _shapeSideX = 0.80f;
	[Tooltip("横の辺が内側へすぼまり始める高さ")]
	[SerializeField, Range(-1f, 0.5f)] private float _shapeTaperHeight = -0.10f;
	[Tooltip("底の幅の半分（中心からの距離）。横の辺より小さいほど下がすぼまる")]
	[SerializeField, Range(0f, 1.5f)] private float _shapeBottomHalfWidth = 0.50f;
	[Tooltip("底の高さ（画面の一番下は -0.5）")]
	[SerializeField, Range(-1f, 0f)] private float _shapeBottomHeight = -0.50f;
	[Tooltip("出っ張った角の丸み。のぞき窓はこの分だけ外へ広がる")]
	[SerializeField, Range(0f, 0.3f)] private float _shapeCornerRadius = 0.04f;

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
	private static readonly int FrameShapeId = Shader.PropertyToID("_FrameShape");
	private static readonly int ShapeTopId = Shader.PropertyToID("_ShapeTop");
	private static readonly int ShapeSideId = Shader.PropertyToID("_ShapeSide");
	private static readonly int ShapeBottomId = Shader.PropertyToID("_ShapeBottom");
	private static readonly int ShapeCornerRadiusId = Shader.PropertyToID("_ShapeCornerRadius");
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
		_material.SetFloat(FrameShapeId, _shape == VisorShape.Character ? 1f : 0f);
		_material.SetVector(ShapeTopId, new Vector4(_shapeTopTipHeight, _shapeTopCornerHeight, 0f, 0f));
		_material.SetVector(ShapeSideId, new Vector4(_shapeSideX, _shapeTaperHeight, 0f, 0f));
		_material.SetVector(ShapeBottomId, new Vector4(_shapeBottomHalfWidth, _shapeBottomHeight, 0f, 0f));
		_material.SetFloat(ShapeCornerRadiusId, _shapeCornerRadius);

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
