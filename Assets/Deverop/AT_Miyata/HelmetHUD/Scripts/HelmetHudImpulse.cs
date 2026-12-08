using System;
using UnityEngine;

// ブースト・被弾などの出来事で、HUD に慣性（ばね）と揺れを付ける。結果は HelmetHudLag に渡して、#5 の遅れ追従のずれに足してもらう。
//   慣性（ばね）  : HUD がぐっと押されて、少し行き過ぎてから戻る（ブースト開始・終了、加速リングなど）
//   揺れ         : 細かく震えて収まる（スタン・爆弾・妨害弾・壁など）
//   加速の慣性    : 前へ加速すると HUD が少し奥へ（小さく）、減速すると少し手前へ（大きく）。常に効く
// 出来事はプレイヤー（RacerManagerBase / PlayerFlightController。AT_Kawamata）の通知を受け取るだけで、相手のファイルは変えない。
// 時間は Time.deltaTime で進めるので、ヒットストップ中・ポーズ中は止まる。
// HelmetHudLag（実行順 1000）より先に計算する。
[DefaultExecutionOrder(990)]
public class HelmetHudImpulse : MonoBehaviour {
	[Serializable]
	private class Reaction {
		[Tooltip("HUD を押す向きと量（Canvas の単位。1920x1080 基準なら px）。押された後、ばねで戻る")]
		public Vector2 Offset;
		[Tooltip("HUD の大きさを押す量（-0.04 で一瞬 4% 小さく＝奥へ押される）。ばねで戻る")]
		public float Scale;
		[Tooltip("揺れの大きさ（Canvas の単位）。0 で揺れない")]
		public float Shake;

		public Reaction(Vector2 offset, float scale, float shake) {
			Offset = offset;
			Scale = scale;
			Shake = shake;
		}
	}

	[Tooltip("ずれを渡す相手。未指定なら同じオブジェクト → シーン内の順に探す")]
	[SerializeField] private HelmetHudLag _hudLag;
	[Tooltip("プレイヤー。未指定ならシーンから探す")]
	[SerializeField] private PlayerManager _player;
	[Tooltip("加速の慣性で前後の速さを見るカメラ。未指定なら Camera.main")]
	[SerializeField] private Camera _camera;

	[Header("ばね（慣性）")]
	[Tooltip("ばねの揺れの速さ（1秒あたりの往復回数）。大きいほどキビキビ戻る")]
	[SerializeField, Range(0.5f, 15f)] private float _springFrequency = 4f;
	[Tooltip("ばねの止まりやすさ。1 で行き過ぎずに戻る、小さいほど行き過ぎて何度か揺れる")]
	[SerializeField, Range(0.05f, 1f)] private float _springDamping = 0.45f;

	[Header("揺れ")]
	[Tooltip("揺れが収まるまでの秒数")]
	[SerializeField, Range(0.05f, 2f)] private float _shakeDuration = 0.4f;
	[Tooltip("揺れの細かさ（1秒あたりの回数）")]
	[SerializeField, Range(1f, 60f)] private float _shakeFrequency = 18f;

	[Header("加速の慣性（常に）")]
	[Tooltip("前後の加速 1m/秒² あたりの大きさの変化。加速で小さく、減速で大きくなる。0 で使わない")]
	[SerializeField, Range(0f, 0.01f)] private float _scalePerAcceleration = 0.002f;
	[Tooltip("加速の慣性による大きさの変化の上限（0.05 で ±5%）")]
	[SerializeField, Range(0f, 0.2f)] private float _maxAccelerationScale = 0.05f;
	[Tooltip("速さ・加速をならす時間（秒）。カメラの揺れで細かく震えるときは大きくする")]
	[SerializeField, Range(0.01f, 1f)] private float _accelerationSmoothTime = 0.15f;

	[Header("出来事ごとの反応")]
	[Tooltip("ブースト開始：奥へ押される")]
	[SerializeField] private Reaction _boostStarted = new Reaction(new Vector2(0f, -15f), -0.04f, 0f);
	[Tooltip("ブースト終了：前へ戻る")]
	[SerializeField] private Reaction _boostEnded = new Reaction(new Vector2(0f, 6f), 0.02f, 0f);
	[Tooltip("タックルを受けてスタンした")]
	[SerializeField] private Reaction _stunStarted = new Reaction(Vector2.zero, 0.03f, 25f);
	[Tooltip("妨害弾を受けた")]
	[SerializeField] private Reaction _jammerHit = new Reaction(Vector2.zero, 0.02f, 15f);
	[Tooltip("シールドで防いだ")]
	[SerializeField] private Reaction _shieldBlocked = new Reaction(Vector2.zero, 0.01f, 8f);
	[Tooltip("自分のタックルが当たった")]
	[SerializeField] private Reaction _boostHitLanded = new Reaction(Vector2.zero, 0.01f, 8f);
	[Tooltip("加速リングをくぐった")]
	[SerializeField] private Reaction _speedRing = new Reaction(new Vector2(0f, -10f), -0.03f, 0f);
	[Tooltip("減速リング（妨害弾で変わった加速リング）をくぐった")]
	[SerializeField] private Reaction _slowRing = new Reaction(new Vector2(0f, 8f), 0.03f, 6f);
	[Tooltip("爆弾が爆発した")]
	[SerializeField] private Reaction _bomb = new Reaction(Vector2.zero, 0.03f, 25f);
	[Tooltip("減速エリアに入った")]
	[SerializeField] private Reaction _slowZone = new Reaction(new Vector2(0f, 6f), 0.02f, 0f);
	[Tooltip("壁に当たった（当たった強さ 0～1 を掛ける）")]
	[SerializeField] private Reaction _wallHit = new Reaction(Vector2.zero, 0.01f, 15f);

	[Header("確認用")]
	[Tooltip("ON にすると、出来事が起きたときに Console に出す")]
	[SerializeField] private bool _showDebugLogs;

	private PlayerFlightController _flight;
	private bool _subscribed;

	private Vector2 _springOffset;
	private Vector2 _springOffsetVelocity;
	private float _springScale;
	private float _springScaleVelocity;

	private float _shakeAmplitude;
	private float _shakeTimeLeft;
	private float _shakeTime;
	private float _shakeSeed;

	private Vector3 _previousCameraPosition;
	private bool _hasPreviousCamera;
	private float _smoothedSpeed;
	private float _speedSmoothing;
	private float _previousSmoothedSpeed;
	private float _accelerationScale;
	private float _accelerationScaleSmoothing;

	private void Awake() {
		if (_hudLag == null) {
			_hudLag = GetComponent<HelmetHudLag>();
		}
		if (_hudLag == null) {
			_hudLag = FindFirstObjectByType<HelmetHudLag>();
		}
		if (_hudLag == null) {
			Debug.LogWarning("[HelmetHudImpulse] HelmetHudLag が見つからないので、HUD を動かせません。", this);
		}
		_shakeSeed = UnityEngine.Random.value * 100f;
	}

	private void OnEnable() {
		_hasPreviousCamera = false;
		TrySubscribe();
	}

	private void OnDisable() {
		Unsubscribe();
	}

	// 外から反応を起こす（確認用・他の演出から呼ぶ用）
	public void Play(Vector2 offset, float scale, float shake) {
		Kick(new Reaction(offset, scale, shake), 1f, "Play");
	}

	private void LateUpdate() {
		if (!_subscribed) {
			TrySubscribe();
		}

		float dt = Time.deltaTime;
		if (dt > 0f) {
			UpdateSpring(dt);
			UpdateShake(dt);
			UpdateAcceleration(dt);
		}

		if (_hudLag != null) {
			_hudLag.AddOffset(_springOffset + GetShakeOffset());
			_hudLag.AddScale(_springScale + _accelerationScale);
		}
	}

	// ばね：目標 0 に向かって、行き過ぎながら戻る
	private void UpdateSpring(float dt) {
		float omega = 2f * Mathf.PI * _springFrequency;
		float k = omega * omega;
		float c = 2f * _springDamping * omega;
		// 大きな dt でも暴れないよう、細かく分けて進める
		int steps = Mathf.CeilToInt(dt / 0.005f);
		float h = dt / steps;
		for (int i = 0; i < steps; i++) {
			_springOffsetVelocity += (-k * _springOffset - c * _springOffsetVelocity) * h;
			_springOffset += _springOffsetVelocity * h;
			_springScaleVelocity += (-k * _springScale - c * _springScaleVelocity) * h;
			_springScale += _springScaleVelocity * h;
		}
	}

	private void UpdateShake(float dt) {
		if (_shakeTimeLeft <= 0f) {
			return;
		}
		_shakeTimeLeft = Mathf.Max(0f, _shakeTimeLeft - dt);
		_shakeTime += dt;
	}

	private Vector2 GetShakeOffset() {
		if (_shakeTimeLeft <= 0f || _shakeDuration <= 0f) {
			return Vector2.zero;
		}
		float rate = _shakeTimeLeft / _shakeDuration;
		float amplitude = _shakeAmplitude * rate * rate;
		float t = _shakeTime * _shakeFrequency;
		float x = Mathf.PerlinNoise(_shakeSeed, t) * 2f - 1f;
		float y = Mathf.PerlinNoise(_shakeSeed + 37.1f, t) * 2f - 1f;
		return new Vector2(x, y) * amplitude;
	}

	// 加速の慣性：カメラの前後の速さの変化から、HUD の大きさを少し変える
	private void UpdateAcceleration(float dt) {
		var targetCamera = _camera != null ? _camera : Camera.main;
		if (targetCamera == null || _scalePerAcceleration <= 0f) {
			_accelerationScale = Mathf.SmoothDamp(_accelerationScale, 0f, ref _accelerationScaleSmoothing, _accelerationSmoothTime, Mathf.Infinity, dt);
			return;
		}

		Transform cameraTransform = targetCamera.transform;
		Vector3 position = cameraTransform.position;
		if (!_hasPreviousCamera) {
			_previousCameraPosition = position;
			_hasPreviousCamera = true;
			_smoothedSpeed = 0f;
			_previousSmoothedSpeed = 0f;
			_speedSmoothing = 0f;
			return;
		}

		float forwardSpeed = Vector3.Dot(position - _previousCameraPosition, cameraTransform.forward) / dt;
		_previousCameraPosition = position;
		// リトライなどで位置が飛んだときは、大きな加速として扱わない
		if (Mathf.Abs(forwardSpeed - _smoothedSpeed) > 500f) {
			_smoothedSpeed = forwardSpeed;
			_previousSmoothedSpeed = forwardSpeed;
			return;
		}

		_smoothedSpeed = Mathf.SmoothDamp(_smoothedSpeed, forwardSpeed, ref _speedSmoothing, _accelerationSmoothTime, Mathf.Infinity, dt);
		float acceleration = (_smoothedSpeed - _previousSmoothedSpeed) / dt;
		_previousSmoothedSpeed = _smoothedSpeed;

		float goal = Mathf.Clamp(-acceleration * _scalePerAcceleration, -_maxAccelerationScale, _maxAccelerationScale);
		_accelerationScale = Mathf.SmoothDamp(_accelerationScale, goal, ref _accelerationScaleSmoothing, _accelerationSmoothTime, Mathf.Infinity, dt);
	}

	// 反応を起こす。ばねには「速さ」として与えるので、だいたい指定した量まで押されてから戻る
	private void Kick(Reaction reaction, float strength, string label) {
		float omega = 2f * Mathf.PI * _springFrequency;
		_springOffsetVelocity += reaction.Offset * strength * omega;
		_springScaleVelocity += reaction.Scale * strength * omega;

		float shake = reaction.Shake * strength;
		if (shake > 0f) {
			float currentAmplitude = _shakeDuration > 0f ? _shakeAmplitude * Mathf.Pow(_shakeTimeLeft / _shakeDuration, 2f) : 0f;
			_shakeAmplitude = Mathf.Max(currentAmplitude, shake);
			_shakeTimeLeft = _shakeDuration;
		}

		if (_showDebugLogs) {
			Debug.Log($"[HelmetHudImpulse] {label}（強さ {strength:0.00}）", this);
		}
	}

	private void TrySubscribe() {
		if (_subscribed) {
			return;
		}
		if (_player == null) {
			_player = HudReferenceResolver.FindPlayerComponent<PlayerManager>();
		}
		if (_player == null) {
			return;
		}
		_flight = _player.GetComponentInChildren<PlayerFlightController>(true);

		_player.BoostStarted += OnBoostStarted;
		_player.BoostEnded += OnBoostEnded;
		_player.StunStarted += OnStunStarted;
		_player.JammerHit += OnJammerHit;
		_player.ShieldBlocked += OnShieldBlocked;
		_player.BoostHitLanded += OnBoostHitLanded;
		_player.GimmickActivated += OnGimmickActivated;
		if (_flight != null) {
			_flight.WallHit += OnWallHit;
		}
		_subscribed = true;
	}

	private void Unsubscribe() {
		if (!_subscribed) {
			return;
		}
		if (_player != null) {
			_player.BoostStarted -= OnBoostStarted;
			_player.BoostEnded -= OnBoostEnded;
			_player.StunStarted -= OnStunStarted;
			_player.JammerHit -= OnJammerHit;
			_player.ShieldBlocked -= OnShieldBlocked;
			_player.BoostHitLanded -= OnBoostHitLanded;
			_player.GimmickActivated -= OnGimmickActivated;
		}
		if (_flight != null) {
			_flight.WallHit -= OnWallHit;
		}
		_subscribed = false;
	}

	private void OnBoostStarted() {
		Kick(_boostStarted, 1f, "ブースト開始");
	}

	private void OnBoostEnded() {
		Kick(_boostEnded, 1f, "ブースト終了");
	}

	private void OnStunStarted() {
		Kick(_stunStarted, 1f, "スタン");
	}

	private void OnJammerHit(JammerTypeProfile profile) {
		Kick(_jammerHit, 1f, "妨害弾を受けた");
	}

	private void OnShieldBlocked() {
		Kick(_shieldBlocked, 1f, "シールドで防いだ");
	}

	private void OnBoostHitLanded(EBoostHitResult result) {
		if (result == EBoostHitResult.Ignored) {
			return;
		}
		Kick(_boostHitLanded, 1f, $"タックルが当たった（{result}）");
	}

	private void OnGimmickActivated(CourseGimmickBase gimmick) {
		if (gimmick is SpeedRing ring) {
			if (ring.IsSlowing) {
				Kick(_slowRing, 1f, "減速リング");
			} else {
				Kick(_speedRing, 1f, "加速リング");
			}
		} else if (gimmick is Bomb) {
			Kick(_bomb, 1f, "爆弾");
		} else if (gimmick is SlowZone) {
			Kick(_slowZone, 1f, "減速エリア");
		}
	}

	private void OnWallHit(float impact) {
		Kick(_wallHit, Mathf.Clamp01(impact), "壁");
	}
}
