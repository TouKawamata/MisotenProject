using UnityEngine;

// 通信で届いた、レーサー1人分のある瞬間の状態。RemoteRacerが補間に使う。
public struct NetworkRacerSnapshot
{
    // 送った側のPCの時計（Time.unscaledTimeAsDouble。秒）。位置を計算したフレームの時刻。
    // NGOのServerTimeは各PCの推定値で細かく揺れ、60m/sでは10msの揺れが0.6mの跳びになるので、予測の時間軸には自分の時計を使う。
    // 受け取った側は、ReceivedTimeとの差から2台の時計のずれを求めて、自分の時計に直す（RemoteRacer）。
    public double SenderTime;

    // 受け取った側のPCの時計（Time.unscaledTimeAsDouble）で、届いたフレームの時刻。
    public double ReceivedTime;

    public Vector3 Position;

    public Quaternion Rotation;

    // ワールド座標の速度（m/s。PlayerFlightController.Velocity）。押し出し（加速リング・シールドで防いだときなど）の分は入らないので、
    // 予測には届いた位置の差から出した速度を使い、これは状態が1つしか無いときだけ使う。
    public Vector3 Velocity;

    public bool IsBoosting;

    public bool IsShielding;

    public bool IsStunned;
}
