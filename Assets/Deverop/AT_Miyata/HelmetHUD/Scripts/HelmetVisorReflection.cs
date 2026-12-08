using UnityEngine;
using UnityEngine.UI;

// バイザーの映り込み・汚れを画面全体に重ねる。光の筋・汚れ（くもり）・上の方の色味の3つ。
// 起動時に専用のCanvas（Screen Space - Overlay）を自分の子に作るので、空のGameObjectにこのコンポーネントを付けるだけで使える。
// 描画順は HelmetVisorOverlay（-100）より手前、HUD（0）より奥。
// 光の筋はカメラの向きの変化を少し遅れて追う形でずれるので、外の光が映り込んでいるように見える。汚れはヘルメットに付いているので動かない。
// 値は毎フレームマテリアルに書き込むので、再生中にInspectorで変えるとすぐ反映される。
public class HelmetVisorReflection : MonoBehaviour {
	[Tooltip("描画に使うシェーダー（UI/AT_Miyata/HelmetVisorReflection）。追加したときに自動で入る")]
	[SerializeField] private Shader _shader;
	[Tooltip("Canvasの描画順（大きいほど手前）。HelmetVisorOverlay（-100）より手前、HUD（0）より奥にする")]
	[SerializeField] private int _sortingOrder = -90;
	[Tooltip("全体の濃さ。0で何も重ねない（演出の確認用）")]
	[SerializeField, Range(0f, 1f)] private float _overallOpacity = 1f;
	[Tooltip("光の筋を動かすときに見るカメラ。未指定なら Camera.main")]
	[SerializeField] private Camera _camera;

	[Header("色味のグラデーション（バイザーのコーティング）")]
	[Tooltip("上の方に重ねる色。アルファが濃さ。0で消える")]
	[SerializeField] private Color _tintColor = new Color(0.3f, 0.8f, 1f, 0.06f);
	[Tooltip("色が付き始める高さ（0＝下端、1＝上端）")]
	[SerializeField, Range(0f, 1f)] private float _tintStart = 0.6f;

	[Header("汚れ・くもり")]
	[Tooltip("汚れの色。アルファが濃さ。0で消える")]
	[SerializeField] private Color _smudgeColor = new Color(0.85f, 0.9f, 0.95f, 0.08f);
	[Tooltip("汚れの細かさ。大きいほど細かいまだらになる")]
	[SerializeField, Range(0.5f, 20f)] private float _smudgeScale = 3f;
	[Tooltip("汚れが出るしきい値。大きいほど汚れの範囲が狭くなる")]
	[SerializeField, Range(0f, 1f)] private float _smudgeThreshold = 0.45f;
	[Tooltip("画面の中心から、汚れを出さない範囲（中心0～端1）。前を見やすくする")]
	[SerializeField, Range(0f, 1.5f)] private float _smudgeClearRadius = 0.35f;
	[Tooltip("汚れの画像（任意）。指定するとノイズの代わりに使う。白（または不透明）の部分が汚れになる")]
	[SerializeField] private Texture _smudgeTexture;

	[Header("光の筋（映り込み）")]
	[Tooltip("光の筋の色。アルファが明るさ。0で消える")]
	[SerializeField] private Color _sheenColor = new Color(1f, 1f, 1f, 0.05f);
	[Tooltip("筋の傾き（度）。0で水平、プラスで右上がり")]
	[SerializeField, Range(-90f, 90f)] private float _sheenAngle = 35f;
	[Tooltip("筋の太さ（画面の高さを1とした割合）")]
	[SerializeField, Range(0.005f, 0.5f)] private float _sheenWidth = 0.08f;
	[Tooltip("筋の長さ（画面の高さを1とした割合）")]
	[SerializeField, Range(0.05f, 2f)] private float _sheenLength = 0.6f;
	[Tooltip("1本目の筋の位置（画面の中心0、画面の高さを1とした座標。xは左右、yは上下）")]
	[SerializeField] private Vector2 _sheen1Position = new Vector2(-0.45f, 0.25f);
	[Tooltip("1本目の筋の明るさの割合")]
	[SerializeField, Range(0f, 1f)] private float _sheen1Strength = 1f;
	[Tooltip("2本目の筋の位置")]
	[SerializeField] private Vector2 _sheen2Position = new Vector2(-0.3f, 0.3f);
	[Tooltip("2本目の筋の明るさの割合。0で1本だけになる")]
	[SerializeField, Range(0f, 1f)] private float _sheen2Strength = 0.5f;

	[Header("光の筋の動き")]
	[Tooltip("カメラが1度回ったときに筋がずれる量（画面の高さを1とした割合）")]
	[SerializeField, Range(0f, 0.05f)] private float _sheenFollowPerDegree = 0.01f;
	[Tooltip("筋がずれる量の上限（画面の高さを1とした割合）")]
	[SerializeField, Range(0f, 1f)] private float _sheenMaxOffset = 0.25f;
	[Tooltip("筋が元の位置に戻る速さ。大きいほど早く戻る")]
	[SerializeField, Range(0.1f, 20f)] private float _sheenReturnSpeed = 3f;

	private static readonly int AspectId = Shader.PropertyToID("_Aspect");
	private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
	private static readonly int TintStartId = Shader.PropertyToID("_TintStart");
	private static readonly int SmudgeColorId = Shader.PropertyToID("_SmudgeColor");
	private static readonly int SmudgeScaleId = Shader.PropertyToID("_SmudgeScale");
	private static readonly int SmudgeThresholdId = Shader.PropertyToID("_SmudgeThreshold");
	private static readonly int SmudgeClearRadiusId = Shader.PropertyToID("_SmudgeClearRadius");
	private static readonly int SmudgeTexId = Shader.PropertyToID("_SmudgeTex");
	private static readonly int SmudgeTexWeightId = Shader.PropertyToID("_SmudgeTexWeight");
	private static readonly int SheenColorId = Shader.PropertyToID("_SheenColor");
	private static readonly int SheenAngleId = Shader.PropertyToID("_SheenAngle");
	private static readonly int SheenWidthId = Shader.PropertyToID("_SheenWidth");
	private static readonly int SheenLengthId = Shader.PropertyToID("_SheenLength");
	private static readonly int Sheen1Id = Shader.PropertyToID("_Sheen1");
	private static readonly int Sheen2Id = Shader.PropertyToID("_Sheen2");
	private static readonly int SheenOffsetId = Shader.PropertyToID("_SheenOffset");

	private const string ShaderName = "UI/AT_Miyata/HelmetVisorReflection";

	private Material _material;
	private RawImage _image;
	private Quaternion _laggedRotation;
	private bool _hasLaggedRotation;

	private void Awake() {
		if (_shader == null) {
			_shader = Shader.Find(ShaderName);
		}
		if (_shader == null) {
			Debug.LogError($"[HelmetVisorReflection] シェーダー {ShaderName} が見つかりません。Inspector の Shader に割り当ててください。", this);
			enabled = false;
			return;
		}

		_material = new Material(_shader);
		_material.hideFlags = HideFlags.DontSave;
		BuildCanvas();
		ApplyParameters(Vector2.zero);
	}

	private void LateUpdate() {
		ApplyParameters(UpdateSheenOffset());
	}

	private void OnEnable() {
		_hasLaggedRotation = false;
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
		var canvasObject = new GameObject("HelmetVisorReflection_Canvas");
		canvasObject.transform.SetParent(transform, false);
		var canvas = canvasObject.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = _sortingOrder;

		var imageObject = new GameObject("Reflection");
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

	// カメラの向きを遅れて追う「遅れた向き」と今の向きの差から、光の筋のずれを求める
	private Vector2 UpdateSheenOffset() {
		var targetCamera = _camera != null ? _camera : Camera.main;
		if (targetCamera == null) {
			return Vector2.zero;
		}

		Quaternion current = targetCamera.transform.rotation;
		if (!_hasLaggedRotation) {
			_laggedRotation = current;
			_hasLaggedRotation = true;
		}
		float t = 1f - Mathf.Exp(-_sheenReturnSpeed * Time.deltaTime);
		_laggedRotation = Quaternion.Slerp(_laggedRotation, current, t);

		// 遅れた向きを、今のカメラから見た角度（左右・上下）に直す
		Vector3 laggedForward = Quaternion.Inverse(current) * (_laggedRotation * Vector3.forward);
		float yaw = Mathf.Atan2(laggedForward.x, laggedForward.z) * Mathf.Rad2Deg;
		float pitch = Mathf.Atan2(laggedForward.y, new Vector2(laggedForward.x, laggedForward.z).magnitude) * Mathf.Rad2Deg;

		// 映り込みは「遅れた向き」の方に残るので、カメラが右を向くと筋は左へずれる
		Vector2 offset = new Vector2(yaw, pitch) * _sheenFollowPerDegree;
		return Vector2.ClampMagnitude(offset, _sheenMaxOffset);
	}

	private void ApplyParameters(Vector2 sheenOffset) {
		if (_material == null) {
			return;
		}

		float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
		_material.SetFloat(AspectId, aspect);

		_material.SetColor(TintColorId, _tintColor);
		_material.SetFloat(TintStartId, _tintStart);

		_material.SetColor(SmudgeColorId, _smudgeColor);
		_material.SetFloat(SmudgeScaleId, _smudgeScale);
		_material.SetFloat(SmudgeThresholdId, _smudgeThreshold);
		_material.SetFloat(SmudgeClearRadiusId, _smudgeClearRadius);
		_material.SetTexture(SmudgeTexId, _smudgeTexture != null ? _smudgeTexture : Texture2D.blackTexture);
		_material.SetFloat(SmudgeTexWeightId, _smudgeTexture != null ? 1f : 0f);

		_material.SetColor(SheenColorId, _sheenColor);
		_material.SetFloat(SheenAngleId, _sheenAngle);
		_material.SetFloat(SheenWidthId, _sheenWidth);
		_material.SetFloat(SheenLengthId, _sheenLength);
		_material.SetVector(Sheen1Id, new Vector4(_sheen1Position.x, _sheen1Position.y, _sheen1Strength, 0f));
		_material.SetVector(Sheen2Id, new Vector4(_sheen2Position.x, _sheen2Position.y, _sheen2Strength, 0f));
		_material.SetVector(SheenOffsetId, new Vector4(sheenOffset.x, sheenOffset.y, 0f, 0f));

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
