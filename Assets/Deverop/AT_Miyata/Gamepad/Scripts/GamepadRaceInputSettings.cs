using UnityEngine;

// GamepadRaceInput の調整値。考え方は TrackingRaceInputSettings（体の傾き）と同じ。
[System.Serializable]
public class GamepadRaceInputSettings {
	[Header("傾き（ジャイロ付きのパッド：PS4・PS5・Switch Pro・Joy-Con）")]
	[Tooltip("ONにすると、パッド本体の傾きで移動する")]
	public bool useTilt = true;

	[Tooltip("この角度（度）まで傾けると、入力が1.0になる")]
	public float maxTiltAngle = 30f;

	[Tooltip("この角度（度）未満の傾きは0として扱う（持っているだけで動かないように）")]
	public float tiltDeadZoneAngle = 4f;

	[Tooltip("1.0で角度に比例（線形）。1より小さいと中間域で早めに値が出やすくなる")]
	[Range(0.3f, 1f)]
	public float tiltResponseCurve = 0.8f;

	[Tooltip("値の変化を滑らかにする時定数（秒）。0で平滑化なし")]
	[Min(0f)]
	public float tiltSmoothingTime = 0.05f;

	[Tooltip("ONで左右を反転する（右に傾けて左に動くときに入れる）")]
	public bool invertHorizontal = false;

	[Tooltip("ONで上下を反転する。OFF：パッドの奥側を上げる（手前に倒す）と上")]
	public bool invertVertical = false;

	[Tooltip("ONにすると、パッドをつないだとき・切り替えたときの傾きを「まっすぐ」とする（OFFなら、上のボタン（△・Y・Switch は X）を押すまで傾きを使わない）")]
	public bool recenterOnConnect = true;

	[Header("スティック")]
	[Tooltip("ONにすると、左スティックでも移動できる（傾きと大きい方を使う。ジャイロの無いパッドはスティックだけで動く）")]
	public bool useStick = true;
}
