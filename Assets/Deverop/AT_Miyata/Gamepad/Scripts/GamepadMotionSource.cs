using System;
using System.Threading.Tasks;
using UnityEngine;

// JoyShockLibrary でジャイロ付きのパッド（PS4・PS5・Switch Pro・Joy-Con）を探し、パッドから見た重力の向きを毎フレーム読む。
// 傾きの計算（ニュートラル・角度・Move への変換）は GamepadRaceInput が行う。ここは読むだけ。
//  - パッドの抜き差しに対応するため、_rescanInterval ごとに探し直す（探す処理は時間がかかることがあるので別スレッドで行う）。
//  - 複数つながっているときは、Joy-Con（片方）より普通のパッドを優先し、使っているパッドがつながっている間は切り替えない。
//  - DLL が読めない（Windows 以外など）ときは警告を1回だけ出し、HasMotion は常に false（パッドはスティックで動かせる）。
// TrackingRaceInputBootstrapper が無ければ自分で追加するので、シーンに置かなくてよい。
public class GamepadMotionSource : MonoBehaviour {
	// 一度に受け取る deviceId の最大数
	private const int MaxDevices = 8;

	[Tooltip("パッドを探し直す間隔（秒）。抜き差ししたパッドは、この時間の後で使えるようになる")]
	[Min(0.5f)]
	[SerializeField] private float _rescanInterval = 2f;

	[Tooltip("ONにすると、パッドが静止しているときにジャイロのずれを自動で補正する（傾きの計算の精度が上がる）")]
	[SerializeField] private bool _autoCalibrateGyro = true;

	[Tooltip("ONにすると、パッドの接続・切断を Console に出す")]
	[SerializeField] private bool _showDebugLogs = true;

	// DLL を読めたか（読めなければ以降は何もしない）
	private bool _libraryAvailable = true;
	// 別スレッドで行っているパッドの検索（null なら検索していない）
	private Task<int[]> _connectTask;
	// 次に探し直すまでの秒数
	private float _rescanTimer;
	// 使っているパッドの deviceId（-1 は無し）
	private int _deviceHandle = -1;
	// 最新の重力の向き（パッドのローカル座標。長さは約1）
	private Vector3 _gravity;
	// 重力の向きが読めているか
	private bool _hasMotion;
	// パッドを切り替えたり接続し直したりするたびに増える番号（GamepadRaceInput がニュートラルを測り直すのに使う）
	private int _deviceGeneration;

	// ジャイロ付きのパッドの重力の向きが読めているか
	public bool HasMotion => _hasMotion;

	// パッドから見た重力の向き（パッドのローカル座標。HasMotion が false のときは使わない）
	public Vector3 Gravity => _gravity;

	// 使っているパッドの種類（JoyShockLibraryNative.Type〇〇。無ければ0）
	public int ControllerType { get; private set; }

	// パッドを切り替えたり接続し直したりするたびに増える番号
	public int DeviceGeneration => _deviceGeneration;

	// DLL を読めたか（false なら傾きは使えない）
	public bool IsLibraryAvailable => _libraryAvailable;

	// 使っているパッドの種類の名前（デバッグ表示用）
	public string ControllerTypeName {
		get {
			switch (ControllerType) {
				case JoyShockLibraryNative.TypeJoyConLeft:
					return "Joy-Con (L)";
				case JoyShockLibraryNative.TypeJoyConRight:
					return "Joy-Con (R)";
				case JoyShockLibraryNative.TypeProController:
					return "Switch Pro";
				case JoyShockLibraryNative.TypeDualShock4:
					return "DualShock 4";
				case JoyShockLibraryNative.TypeDualSense:
					return "DualSense";
				default:
					return "なし";
			}
		}
	}

	private void OnEnable() {
		_rescanTimer = 0f;
	}

	private void Update() {
		// 判定：DLL を読めなかったか（読めなければ傾きは使えない）
		if (!_libraryAvailable) {
			_hasMotion = false;
			return;
		}

		try {
			UpdateConnection();
			UpdateMotion();
		} catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException) {
			DisableLibrary(e);
		}
	}

	// アプリの終了時・再生の終了時・シーンの切り替え時に接続を切る（Editor では DLL が読まれたまま残るため、切らないと次の再生でつながらないことがある）。
	private void OnDestroy() {
		// 判定：DLL を使っていたか
		if (!_libraryAvailable) {
			return;
		}

		// 判定：探している途中か（終わるのを待ってから切らないと、切った後で接続されてしまう）
		if (_connectTask != null) {
			try {
				_connectTask.Wait(1000);
			} catch (AggregateException) {
				// 検索の失敗は Update で警告済みか、もう関係ないので無視する
			}
		}

		try {
			JoyShockLibraryNative.JslDisconnectAndDisposeAll();
		} catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException) {
			// 一度も読めていないときはここに来るが、何もしなくてよい
		}
	}

	// パッドを探す（別スレッド）・探した結果から使うパッドを選ぶ。
	private void UpdateConnection() {
		// 判定：探している途中か（終わっていれば結果を受け取る）
		if (_connectTask != null) {
			// 判定：まだ終わっていないか
			if (!_connectTask.IsCompleted) {
				return;
			}

			Task<int[]> task = _connectTask;
			_connectTask = null;
			// 判定：別スレッドで例外が起きたか（DLL が読めないなど）
			if (task.IsFaulted) {
				Exception inner = task.Exception != null ? task.Exception.GetBaseException() : null;
				// 判定：DLL の問題か（それなら傾きを使わない）
				if (inner is DllNotFoundException || inner is EntryPointNotFoundException || inner is BadImageFormatException) {
					DisableLibrary(inner);
					return;
				}

				Debug.LogWarning($"GamepadMotionSource: パッドの検索に失敗しました：{inner}", this);
			} else {
				SelectDevice(task.Result);
			}
		}

		_rescanTimer -= Time.unscaledDeltaTime;
		// 判定：探し直す時間になったか
		if (_rescanTimer <= 0f) {
			_rescanTimer = _rescanInterval;
			_connectTask = Task.Run(ConnectDevices);
		}
	}

	// 別スレッドで実行：パッドを登録して、つながっている deviceId を返す。
	private static int[] ConnectDevices() {
		JoyShockLibraryNative.JslConnectDevices();
		int[] handles = new int[MaxDevices];
		int count = JoyShockLibraryNative.JslGetConnectedDeviceHandles(handles, MaxDevices);
		count = Mathf.Clamp(count, 0, MaxDevices);
		int[] result = new int[count];
		Array.Copy(handles, result, count);
		return result;
	}

	// つながっているパッドから使うパッドを選ぶ。今使っているパッドがまだつながっていれば、そのまま使う。
	private void SelectDevice(int[] handles) {
		// 判定：今使っているパッドがまだつながっているか
		if (_deviceHandle >= 0 && Array.IndexOf(handles, _deviceHandle) >= 0 && JoyShockLibraryNative.JslStillConnected(_deviceHandle)) {
			return;
		}

		int best = -1;
		int bestType = 0;
		foreach (int handle in handles) {
			int type = JoyShockLibraryNative.JslGetControllerType(handle);
			// 判定：まだ選んでいないか、Joy-Con（片方）より普通のパッドか（普通のパッドを優先する）
			if (best < 0 || (IsJoyCon(bestType) && !IsJoyCon(type))) {
				best = handle;
				bestType = type;
			}
		}

		// 判定：使うパッドが変わったか
		if (best == _deviceHandle) {
			return;
		}

		string previousName = ControllerTypeName;
		_deviceHandle = best;
		ControllerType = best >= 0 ? bestType : 0;
		_deviceGeneration++;
		_hasMotion = false;

		// 判定：新しいパッドが見つかったか
		if (best >= 0) {
			JoyShockLibraryNative.JslSetAutomaticCalibration(best, _autoCalibrateGyro);
			// 判定：ログを出す設定か
			if (_showDebugLogs) {
				Debug.Log($"GamepadMotionSource: {ControllerTypeName} の傾きを使います", this);
			}
		}
		// 判定：使っていたパッドが切れたか（ログを出す設定のときだけ出す）
		else if (_showDebugLogs) {
			Debug.Log($"GamepadMotionSource: {previousName} との接続が切れました", this);
		}
	}

	// 使っているパッドの重力の向きを読む。
	private void UpdateMotion() {
		// 判定：パッドを使っていないか、切れたか（切れたら次の検索で選び直す）
		if (_deviceHandle < 0 || !JoyShockLibraryNative.JslStillConnected(_deviceHandle)) {
			_hasMotion = false;
			return;
		}

		JoyShockLibraryNative.MotionState state = JoyShockLibraryNative.JslGetMotionState(_deviceHandle);
		Vector3 gravity = new Vector3(state.gravX, state.gravY, state.gravZ);
		// 判定：重力の向きが計算できているか（つないだ直後は0のことがある）
		_hasMotion = gravity.sqrMagnitude > 0.25f;
		// 判定：計算できていれば値を更新する
		if (_hasMotion) {
			_gravity = gravity.normalized;
		}
	}

	// DLL が読めないので、傾きを使わないようにする（警告は1回だけ）。
	private void DisableLibrary(Exception e) {
		_libraryAvailable = false;
		_hasMotion = false;
		_connectTask = null;
		Debug.LogWarning($"GamepadMotionSource: JoyShockLibrary を読めないため、パッドの傾きは使えません（スティックでは動かせます）：{e.Message}", this);
	}

	private static bool IsJoyCon(int type) {
		return type == JoyShockLibraryNative.TypeJoyConLeft || type == JoyShockLibraryNative.TypeJoyConRight;
	}
}
