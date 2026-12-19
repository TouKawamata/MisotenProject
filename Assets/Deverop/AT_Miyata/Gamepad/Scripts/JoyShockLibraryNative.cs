using System.Runtime.InteropServices;

// JoyShockLibrary（v3.0。MIT License、Julian Smart。ライセンスは Gamepad/Plugins/JoyShockLibrary_LICENSE.md）の関数の宣言。
// Unity の Input System は PS4・PS5・Switch Pro のジャイロ（モーションセンサー）を読めないため、このライブラリで直接読む。
// DLL は Gamepad/Plugins/x64/JoyShockLibrary.dll（Windows 64bit 用）。
// 使う関数だけを宣言している。ほかの関数は JoyShockLibrary.h（https://github.com/JibbSmart/JoyShockLibrary）を参照。
// どの関数も、切断済み・間違った deviceId を渡しても安全（空の値が返るだけ）。スレッドセーフ。
public static class JoyShockLibraryNative {
	private const string DllName = "JoyShockLibrary";

	// JslGetControllerType の戻り値
	public const int TypeJoyConLeft = 1;
	public const int TypeJoyConRight = 2;
	public const int TypeProController = 3;
	public const int TypeDualShock4 = 4;
	public const int TypeDualSense = 5;

	// センサーを合わせて計算した姿勢（JslGetMotionState の戻り値）。
	// grav：パッドから見た重力の向き（パッドのローカル座標）。ジャイロと加速度を合わせて計算しているので、加速度だけより揺れにくい。
	[StructLayout(LayoutKind.Sequential)]
	public struct MotionState {
		public float quatW;
		public float quatX;
		public float quatY;
		public float quatZ;
		public float accelX;
		public float accelY;
		public float accelZ;
		public float gravX;
		public float gravY;
		public float gravZ;
	}

	// 接続されているパッドを登録する。戻り値は接続数。v3 からは、すでに接続しているパッドを切らずに新しいパッドだけを足す。
	[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
	public static extern int JslConnectDevices();

	// 接続しているパッドの deviceId を配列に入れる。戻り値は入れた数。
	[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
	public static extern int JslGetConnectedDeviceHandles([Out] int[] deviceHandleArray, int size);

	// すべてのパッドとの接続を切る。
	[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
	public static extern void JslDisconnectAndDisposeAll();

	// まだ接続されているか（C++ の bool は1バイト）
	[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
	[return: MarshalAs(UnmanagedType.I1)]
	public static extern bool JslStillConnected(int deviceId);

	// 最新の姿勢（重力の向きなど）
	[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
	public static extern MotionState JslGetMotionState(int deviceId);

	// パッドの種類（Type〇〇 の定数）
	[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
	public static extern int JslGetControllerType(int deviceId);

	// ジャイロのずれ（静止していても少し回って見える）を、パッドが静止しているときに自動で補正するか
	[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
	public static extern void JslSetAutomaticCalibration(int deviceId, [MarshalAs(UnmanagedType.I1)] bool enabled);
}
