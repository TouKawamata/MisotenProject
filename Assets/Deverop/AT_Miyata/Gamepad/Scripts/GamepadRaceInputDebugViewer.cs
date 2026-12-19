using UnityEngine;
using UnityEngine.InputSystem;

// ゲームパッドの入力の確認用の表示（OnGUI）。テストシーンに空のオブジェクトを置いて付ける。本番のシーンには置かない。
// 表示：傾きに使っているパッド・重力の向き・ニュートラルからの角度・傾き／スティック／最終の Move・ボタン。F6 で表示・非表示。
// シーンに TrackingRaceInputBootstrapper があればその入力を表示する（調整値も同じ）。無ければ自分で入力を作る（下の Settings を使う）。
public class GamepadRaceInputDebugViewer : MonoBehaviour {
	[Tooltip("シーンに TrackingRaceInputBootstrapper が無いときに使う調整値")]
	[SerializeField] private GamepadRaceInputSettings _settings = new GamepadRaceInputSettings();

	[Tooltip("最初から表示するか（F6 で切り替え）")]
	[SerializeField] private bool _visible = true;

	// 表示する入力
	private GamepadRaceInput _input;
	// 文字のスタイル（OnGUI の中で1回だけ作る）
	private GUIStyle _labelStyle;

	private void Start() {
		TrackingRaceInputBootstrapper bootstrapper = FindFirstObjectByType<TrackingRaceInputBootstrapper>();
		// 判定：Bootstrapper がゲームパッドの入力を作っているか（作っていればそれを表示する）
		if (bootstrapper != null && bootstrapper.GamepadInput != null) {
			_input = bootstrapper.GamepadInput;
			return;
		}

		GamepadMotionSource source = FindFirstObjectByType<GamepadMotionSource>();
		// 判定：傾きを読むコンポーネントが無いか（無ければ自分に追加する）
		if (source == null) {
			source = gameObject.AddComponent<GamepadMotionSource>();
		}

		_input = new GamepadRaceInput(source, _settings);
	}

	private void Update() {
		// 判定：表示を切り替えるキーが押されたか
		if (Keyboard.current != null && Keyboard.current.f6Key.wasPressedThisFrame) {
			_visible = !_visible;
		}

		// 毎フレーム読む（Pressed を取りこぼさないように、表示していなくても評価する）
		if (_input != null) {
			Vector2 unused = _input.Move;
		}
	}

	private void OnGUI() {
		// 判定：表示しない設定か、入力が無いか
		if (!_visible || _input == null) {
			return;
		}

		// 判定：スタイルをまだ作っていないか
		if (_labelStyle == null) {
			_labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 16 };
			_labelStyle.normal.textColor = Color.white;
		}

		GamepadMotionSource source = _input.MotionSource;
		Gamepad pad = Gamepad.current;
		string motionText;
		// 判定：DLL が読めないか
		if (source == null || !source.IsLibraryAvailable) {
			motionText = "傾き：使えない（JoyShockLibrary を読めない）";
		}
		// 判定：ジャイロ付きのパッドが見つかっていないか
		else if (!source.HasMotion) {
			motionText = "傾き：ジャイロ付きのパッドなし（スティックだけ）";
		} else {
			Vector3 g = source.Gravity;
			motionText = $"傾き：{source.ControllerTypeName}  重力 ({g.x:F2}, {g.y:F2}, {g.z:F2})";
		}

		Vector2 angles = _input.TiltAngles;
		Vector2 tilt = _input.TiltMove;
		Vector2 stick = _input.StickMove;
		Vector2 move = _input.Move;
		string[] lines = {
			$"Input System のパッド：{(pad != null ? pad.displayName : "なし")}",
			motionText,
			$"角度（度）：左右 {angles.x:+0.0;-0.0;0.0}  上下 {angles.y:+0.0;-0.0;0.0}  {(_input.IsTiltActive ? "" : "（傾きは止まっている）")}",
			$"傾き ({tilt.x:+0.00;-0.00;0.00}, {tilt.y:+0.00;-0.00;0.00})  スティック ({stick.x:+0.00;-0.00;0.00}, {stick.y:+0.00;-0.00;0.00})",
			$"Move ({move.x:+0.00;-0.00;0.00}, {move.y:+0.00;-0.00;0.00})",
			$"Boost {(_input.BoostHeld ? "ON" : "-")}  Shield {(_input.ShieldHeld ? "ON" : "-")}  Jammer {(_input.JammerPressed ? "発射" : "-")}",
			"△・Y（Switch は X）：今の傾きをまっすぐにする  F6：表示を切り替え",
		};

		const float width = 620f;
		const float lineHeight = 24f;
		Rect area = new Rect(10f, Screen.height - lines.Length * lineHeight - 20f, width, lines.Length * lineHeight + 10f);
		GUI.Box(area, GUIContent.none);
		for (int i = 0; i < lines.Length; i++) {
			GUI.Label(new Rect(area.x + 8f, area.y + 5f + i * lineHeight, width - 16f, lineHeight), lines[i], _labelStyle);
		}
	}
}
