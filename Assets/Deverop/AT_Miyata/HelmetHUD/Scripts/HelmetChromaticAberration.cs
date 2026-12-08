using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// バイザーのレンズ越しに見ている感じを出すため、URP の Chromatic Aberration（画面の端ほど色がずれる）を常に少しかける。
// 共有の Volume アセットは変えず、起動時に専用の Global Volume とプロファイルを自分の子に作る（HelmetLensDistortion と同じ作り）。
// 高橋さんの ChromaticAberrationEffect（スタンなどの一時的な演出、Full Screen Pass）とは別物なので、ぶつからずに重なる。
// カメラの Post Processing が ON になっている必要がある。HUD（Overlay の Canvas）にはかからない。
// 値は毎フレーム書き込むので、再生中にInspectorで変えるとすぐ反映される。
[DefaultExecutionOrder(1000)] // 他のスクリプトが Update / LateUpdate で AddIntensity を呼んだ後に反映する
public class HelmetChromaticAberration : MonoBehaviour {
	[Tooltip("Volume の優先度。他の Volume が Chromatic Aberration を持っていたら、大きい方が勝つ")]
	[SerializeField] private float _volumePriority = 10f;

	[Header("色収差")]
	[Tooltip("常にかける強さ（0～1）。よく見ると縁の色のずれが分かるくらいが目安")]
	[SerializeField, Range(0f, 1f)] private float _baseIntensity = 0.15f;
	[Tooltip("AddIntensity で上乗せした後の上限")]
	[SerializeField, Range(0f, 1f)] private float _maxIntensity = 1f;

	private Volume _volume;
	private VolumeProfile _profile;
	private ChromaticAberration _chromaticAberration;
	private float _extraIntensity;

	// 今フレームだけ強さを上乗せする（ブースト中などに毎フレーム呼ぶ）。複数から呼ぶと足し合わされる。
	public void AddIntensity(float amount) {
		_extraIntensity += amount;
	}

	// 今フレームに実際にかかっている強さ（確認用）
	public float CurrentIntensity { get; private set; }

	private void Awake() {
		var volumeObject = new GameObject("HelmetChromaticAberration_Volume");
		volumeObject.transform.SetParent(transform, false);
		volumeObject.layer = gameObject.layer;

		_profile = ScriptableObject.CreateInstance<VolumeProfile>();
		_profile.hideFlags = HideFlags.DontSave;
		_chromaticAberration = _profile.Add<ChromaticAberration>(true);

		_volume = volumeObject.AddComponent<Volume>();
		_volume.isGlobal = true;
		_volume.sharedProfile = _profile;

		WarnIfPostProcessingOff();
		ApplyParameters();
	}

	private void LateUpdate() {
		ApplyParameters();
		_extraIntensity = 0f;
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
		CurrentIntensity = Mathf.Clamp(_baseIntensity + _extraIntensity, 0f, _maxIntensity);
		_chromaticAberration.intensity.value = CurrentIntensity;
	}

	// カメラの Post Processing が OFF だと何も起きないので、気づけるようにする
	private void WarnIfPostProcessingOff() {
		var camera = Camera.main;
		if (camera == null) {
			return;
		}
		var cameraData = camera.GetUniversalAdditionalCameraData();
		if (cameraData != null && !cameraData.renderPostProcessing) {
			Debug.LogWarning($"[HelmetChromaticAberration] カメラ {camera.name} の Post Processing が OFF なので、色収差がかかりません。", this);
		}
	}
}
