using UnityEngine;

// 通信で届いた、レーサー1人分のある瞬間の状態。RemoteRacerが補間に使う。
public struct NetworkRacerSnapshot
{
    // 送った側のNetworkManager.ServerTime（秒）。補間の時間軸に使う。
    public double ServerTime;

    public Vector3 Position;

    public Quaternion Rotation;

    // ワールド座標の速度（m/s）。今の位置の予測に使う。
    public Vector3 Velocity;

    public bool IsBoosting;

    public bool IsShielding;

    public bool IsStunned;
}
