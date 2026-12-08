using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 曲面のバイザー越しに見ている感じを出すため、URP の Lens Distortion（画面の端ほど歪む）をかける。
// 共有の Volume アセット（GameScene_Volume など）は変えず、起動時に専用の Global Volume とプロファイルを自分の子に作る。
// そのため、空のGameObjectにこのコンポーネントを付けるだけで使える（HelmetVisorOverlay と同じオブジェクトでもよい）。
// カメラの Post Processing が ON になっている必要がある。
// HUD（Screen Space - Overlay の Canvas）はポストエフェクトの後に描かれるので、歪まない。
// 値は毎フレーム書き込むので、再生中にInspectorで変えるとすぐ反映される。
public class HelmetLensDistortion : MonoBehaviour {
	[Tooltip("Volume の優先度。他の Volume が Lens Distortion を持っていたら、大きい方が勝つ")]
	[SerializeField] private float _volumePriority = 10f;
	[Tooltip("全体の効き（Volume の Weight）。0で歪まない（演出の確認用）")]
	[SerializeField, Range(0f, 1f)] private float _weight = 1f;

	[Header("歪み")]
	[Tooltip("歪みの強さ。プラスとマイナスで歪む向きが逆になる。端が外へふくらむ向き（たる型）がバイザーらしい")]
	[SerializeField, Range(-1f, 1f)] private float _intensity = 0.2f;
	[Tooltip("左右方向の歪みの割合")]
	[SerializeField, Range(0f, 1f)] private float _xMultiplier = 1f;
	[Tooltip("上下方向の歪みの割合。左右より小さくすると、横長のバイザーらしくなる")]
	[SerializeField, Range(0f, 1f)] private float _yMultiplier = 0.7f;
	[Tooltip("歪みの中心（画面の左下0～右上1）")]
	[SerializeField] private Vector2 _center = new Vector2(0.5f, 0.5f);
	[Tooltip("画面全体の拡大率。歪みで画面の端に黒い部分や引き伸ばしが見えるときは、1より大きくして隠す")]
	[SerializeField, Range(0.5f, 2f)] private float _scale = 1.05f;

	private Volume _volume;
	private VolumeProfile _profile;
	private LensDistortion _lensDistortion;

	private void Awake() {
		var volumeObject = new GameObject("HelmetLensDistortion_Volume");
		volumeObject.transform.SetParent(transform, false);
		volumeObject.layer = gameObject.layer;

		_profile = ScriptableObject.CreateInstance<VolumeProfile>();
		_profile.hideFlags = HideFlags.DontSave;
		_lensDistortion = _profile.Add<LensDistortion>(true);

		_volume = volumeObject.AddComponent<Volume>();
		_volume.isGlobal = true;
		_volume.sharedProfile = _profile;

		WarnIfPostProcessingOff();
		ApplyParameters();
	}

	private void LateUpdate() {
		ApplyParameters();
	}

	private void OnEnable() {
		if (_volume != null) {
			_volume.enabled = true;
		}
	}

	private void OnDisable() {
		if (_volume != null) {
			_volume.enabled = false;
		}
	}

	private void OnDestroy() {
		if (_profile != null) {
			Destroy(_profile);
		}
	}

	private void ApplyParameters() {
		if (_volume == null) {
			return;
		}

		_volume.priority = _volumePriority;
		_volume.weight = _weight;

		_lensDistortion.intensity.value = _intensity;
		_lensDistortion.xMultiplier.value = _xMultiplier;
		_lensDistortion.yMultiplier.value = _yMultiplier;
		_lensDistortion.center.value = _center;
		_lensDistortion.scale.value = _scale;
	}

	// カメラの Post Processing が OFF だと何も起きないので、気づけるようにする
	private void WarnIfPostProcessingOff() {
		var camera = Camera.main;
		if (camera == null) {
			return;
		}
		var cameraData = camera.GetUniversalAdditionalCameraData();
		if (cameraData != null && !cameraData.renderPostProcessing) {
			Debug.LogWarning($"[HelmetLensDistortion] カメラ {camera.name} の Post Processing が OFF なので、レンズ歪みがかかりません。", this);
		}
	}
}
