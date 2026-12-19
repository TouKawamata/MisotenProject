using UnityEngine;
using UnityEngine.InputSystem;

// ゲームパッドの IRaceInput 実装。
//
// 移動（Move）
//  - 傾き：ジャイロ付きのパッド（PS4・PS5・Switch Pro・Joy-Con）は、本体の傾きで動く。GamepadMotionSource（JoyShockLibrary）から重力の向きを読む。
//          左右に傾ける → x、奥側を上げる／下げる → y。「まっすぐ」（ニュートラル）からの角度を、デッドゾーン〜最大の角度で 0～1 にする。
//          ニュートラルは、パッドをつないだとき（recenterOnConnect）と、上のボタン（△・Y・Switch は X）を押したときの傾き。
//  - スティック：左スティック（Input System）。ジャイロの無いパッド（Xbox など）はこれだけで動く。傾きと大きさが大きい方を使う。
//  - 大きさは1以下に制限する（IRaceInput.Move の約束）。8方向への丸めは飛行制御側で行う。
//
// ボタン（Input System の Gamepad.current。どのパッドでも同じ位置）
//  - ブースト：下のボタン（×・A・Switch は B）か、右トリガー
//  - シールド：右のボタン（○・B・Switch は A）か、左トリガー
//  - 妨害弾  ：左のボタン（□・X・Switch は Y）か、右ショルダー（R1・RB・R）
//  - ニュートラルの測り直し：上のボタン（△・Y・Switch は X）
//
// 傾きの計算：ニュートラルの重力の向き g0 から今の重力の向き g への回転（回転軸×角度）を、パッドの軸ごとに分ける。
//   Z 軸（パッドの手前向き）まわりの回転 → 左右、X 軸（パッドの右向き）まわりの回転 → 上下。
//   重力の向きの符号（下向きか上向きか）が逆でも、2つを両方反転すると外積は変わらないので、結果は同じ。
//   軸の向きは実機で確かめていない。逆に動くときは invertHorizontal / invertVertical を入れる。
public class GamepadRaceInput : IRaceInput {
	// 傾きの元（null なら傾きを使わない）
	private readonly GamepadMotionSource _motionSource;
	// 調整値
	private readonly GamepadRaceInputSettings _settings;

	// 直近で評価したフレーム番号（同じフレームで計算し直さない）
	private int _lastEvaluatedFrame = -1;

	// ニュートラル（まっすぐ）の重力の向き
	private Vector3 _neutralGravity;
	// ニュートラルを測ってあるか
	private bool _hasNeutral;
	// ニュートラルを測ったときのパッドの番号（変わったら測り直す）
	private int _neutralGeneration = -1;

	// 平滑化した傾きの入力
	private float _smoothedTiltX;
	private float _smoothedTiltY;

	// このフレームの値
	private Vector2 _cachedMove;
	private Vector2 _tiltMove;
	private Vector2 _stickMove;
	private Vector2 _tiltAngles;
	private bool _cachedBoostHeld;
	private bool _cachedBoostPressed;
	private bool _cachedShieldHeld;
	private bool _cachedShieldPressed;
	private bool _cachedJammerPressed;

	// 前のフレームで押していたか（Pressed の立ち上がりを見るため）
	private bool _previousBoostHeld;
	private bool _previousShieldHeld;
	private bool _previousJammerHeld;

	// motionSource：傾きの元（null なら傾きを使わない）。settings：調整値（null なら初期値）。
	public GamepadRaceInput(GamepadMotionSource motionSource, GamepadRaceInputSettings settings) {
		_motionSource = motionSource;
		_settings = settings ?? new GamepadRaceInputSettings();
	}

	public Vector2 Move {
		get {
			EnsureUpdatedForCurrentFrame();
			return _cachedMove;
		}
	}

	public bool BoostPressed {
		get {
			EnsureUpdatedForCurrentFrame();
			return _cachedBoostPressed;
		}
	}

	public bool BoostHeld {
		get {
			EnsureUpdatedForCurrentFrame();
			return _cachedBoostHeld;
		}
	}

	public bool ShieldPressed {
		get {
			EnsureUpdatedForCurrentFrame();
			return _cachedShieldPressed;
		}
	}

	public bool ShieldHeld {
		get {
			EnsureUpdatedForCurrentFrame();
			return _cachedShieldHeld;
		}
	}

	public bool JammerPressed {
		get {
			EnsureUpdatedForCurrentFrame();
			return _cachedJammerPressed;
		}
	}

	// 以下はデバッグ表示用（IRaceInput には無い）

	// 傾きを使えているか（ジャイロ付きのパッドがつながっていて、ニュートラルを測ってある）
	public bool IsTiltActive {
		get {
			EnsureUpdatedForCurrentFrame();
			return _settings.useTilt && _motionSource != null && _motionSource.HasMotion && _hasNeutral;
		}
	}

	// ニュートラルからの傾き（度）。x：左右、y：上下（反転の設定は反映済み）
	public Vector2 TiltAngles {
		get {
			EnsureUpdatedForCurrentFrame();
			return _tiltAngles;
		}
	}

	// 傾きだけから作った Move
	public Vector2 TiltMove {
		get {
			EnsureUpdatedForCurrentFrame();
			return _tiltMove;
		}
	}

	// スティックだけから作った Move
	public Vector2 StickMove {
		get {
			EnsureUpdatedForCurrentFrame();
			return _stickMove;
		}
	}

	// 傾きの元（デバッグ表示用）
	public GamepadMotionSource MotionSource => _motionSource;

	// 今の傾きをニュートラル（まっすぐ）にする。傾きが読めていないときは何もしない。
	public void Recenter() {
		// 判定：傾きが読めているか
		if (_motionSource == null || !_motionSource.HasMotion) {
			return;
		}

		_neutralGravity = _motionSource.Gravity;
		_neutralGeneration = _motionSource.DeviceGeneration;
		_hasNeutral = true;
		_smoothedTiltX = 0f;
		_smoothedTiltY = 0f;
	}

	// 1フレームに1回だけ計算する。
	private void EnsureUpdatedForCurrentFrame() {
		// 判定：このフレームはもう計算したか
		if (_lastEvaluatedFrame == Time.frameCount) {
			return;
		}

		_lastEvaluatedFrame = Time.frameCount;
		Gamepad pad = Gamepad.current;

		// 判定：ニュートラルの測り直しのボタンが押されたか
		if (pad != null && pad.buttonNorth.wasPressedThisFrame) {
			Recenter();
		}

		_tiltMove = EvaluateTilt();
		_stickMove = _settings.useStick && pad != null ? Vector2.ClampMagnitude(pad.leftStick.ReadValue(), 1f) : Vector2.zero;
		// 大きさが大きい方を使う（足すと向きが混ざるため。CombinedRaceInput と同じ考え方）
		_cachedMove = _stickMove.sqrMagnitude > _tiltMove.sqrMagnitude ? _stickMove : _tiltMove;

		bool boostHeld = pad != null && (pad.buttonSouth.isPressed || pad.rightTrigger.isPressed);
		bool shieldHeld = pad != null && (pad.buttonEast.isPressed || pad.leftTrigger.isPressed);
		bool jammerHeld = pad != null && (pad.buttonWest.isPressed || pad.rightShoulder.isPressed);

		_cachedBoostPressed = boostHeld && !_previousBoostHeld;
		_cachedBoostHeld = boostHeld;
		_cachedShieldPressed = shieldHeld && !_previousShieldHeld;
		_cachedShieldHeld = shieldHeld;
		_cachedJammerPressed = jammerHeld && !_previousJammerHeld;

		_previousBoostHeld = boostHeld;
		_previousShieldHeld = shieldHeld;
		_previousJammerHeld = jammerHeld;
	}

	// 傾きから Move を作る。使えないときは0に向かって戻す。
	private Vector2 EvaluateTilt() {
		bool available = _settings.useTilt && _motionSource != null && _motionSource.HasMotion;
		// 判定：傾きが読めていて、パッドが変わったか（変わったら、設定によってはニュートラルを測り直す）
		if (available && _motionSource.DeviceGeneration != _neutralGeneration) {
			_hasNeutral = false;
			_neutralGeneration = _motionSource.DeviceGeneration;
			// 判定：つないだときの傾きをニュートラルにする設定か
			if (_settings.recenterOnConnect) {
				Recenter();
			}
		}

		float targetX = 0f;
		float targetY = 0f;
		_tiltAngles = Vector2.zero;
		// 判定：傾きを使えるか（ニュートラルを測ってあるか）
		if (available && _hasNeutral) {
			Vector3 rotation = RotationBetween(_neutralGravity, _motionSource.Gravity);
			// 重力の向きの回転は、パッドの回転と逆向きになる。パッドの手前向き（Z）まわり → 左右、右向き（X）まわり → 上下。
			float horizontalDeg = rotation.z;
			float verticalDeg = -rotation.x;
			// 判定：左右を反転する設定か
			if (_settings.invertHorizontal) {
				horizontalDeg = -horizontalDeg;
			}

			// 判定：上下を反転する設定か
			if (_settings.invertVertical) {
				verticalDeg = -verticalDeg;
			}

			_tiltAngles = new Vector2(horizontalDeg, verticalDeg);
			targetX = Mathf.Sign(horizontalDeg) * ApplyResponse(Mathf.Abs(horizontalDeg));
			targetY = Mathf.Sign(verticalDeg) * ApplyResponse(Mathf.Abs(verticalDeg));
		}

		_smoothedTiltX = Smooth(_smoothedTiltX, targetX, _settings.tiltSmoothingTime);
		_smoothedTiltY = Smooth(_smoothedTiltY, targetY, _settings.tiltSmoothingTime);
		return Vector2.ClampMagnitude(new Vector2(_smoothedTiltX, _smoothedTiltY), 1f);
	}

	// from から to への回転を「回転軸 × 角度（度）」で返す。
	private static Vector3 RotationBetween(Vector3 from, Vector3 to) {
		Vector3 cross = Vector3.Cross(from, to);
		float sin = cross.magnitude;
		// 判定：ほとんど回っていないか（軸が決まらないので0）
		if (sin < 1e-6f) {
			return Vector3.zero;
		}

		float angleDeg = Mathf.Atan2(sin, Vector3.Dot(from, to)) * Mathf.Rad2Deg;
		return cross / sin * angleDeg;
	}

	// デッドゾーン〜最大の角度を0～1にして、カーブ（べき乗）をかける（TrackingRaceInput と同じ考え方）。
	private float ApplyResponse(float angleDeg) {
		// 判定：デッドゾーン以下か（持っているだけで動かないように0）
		if (angleDeg <= _settings.tiltDeadZoneAngle) {
			return 0f;
		}

		float range = Mathf.Max(0.0001f, _settings.maxTiltAngle - _settings.tiltDeadZoneAngle);
		float t = Mathf.Clamp01((angleDeg - _settings.tiltDeadZoneAngle) / range);
		return Mathf.Pow(t, _settings.tiltResponseCurve);
	}

	// 指数平滑化。0以下なら平滑化なし。
	private static float Smooth(float current, float target, float smoothingTime) {
		// 判定：平滑化を行うかどうか
		if (smoothingTime <= 0f) {
			return target;
		}

		float t = 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(0.001f, smoothingTime));
		return Mathf.Lerp(current, target, t);
	}
}
