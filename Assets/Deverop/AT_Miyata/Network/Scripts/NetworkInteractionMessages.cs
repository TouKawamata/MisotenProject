using UnityEngine;

// レーサー同士のやりとりで送るメッセージの中身（段階2で作り、段階3でCPUも入るように広げた）。
// レーサーは「ネットワークの番号」で表す：プレイヤーはSlot（0・1）、CPUは2から（NetworkRacerIds）。
// 担当の機械：プレイヤーはそれぞれのPC、CPUはサーバー。効果は、当てられたレーサーの担当の機械だけがかける。
// サーバーは宛先（TargetId・ShooterIdなど）の担当の機械へ届ける。全員へのもの（弾を撃った・リング・演出・爆弾）は、送った機械以外の全員へ。

public static class NetworkRacerIds
{
    // CPUの番号の始まり（RaceManagerのCPUの欄の順に 2, 3, ...）。
    public const int FirstCpu = 2;

    // 番号の上限（プレイヤー2人＋CPU）。
    public const int Max = 16;

    // 「誰でもない」（リングを狙う弾の標的など）。
    public const int None = -1;

    public static bool IsPlayer(int racerId)
    {
        return racerId >= 0 && racerId < FirstCpu;
    }

    public static bool IsValid(int racerId)
    {
        return racerId >= 0 && racerId < Max;
    }
}

// ブーストの体当たり（当てた側の機械 → 当てられたレーサーの担当の機械）。BoostHitInfoの中身と、当てた側が予測した結果（ずれたかをログで見るため）。
public struct NetworkBoostHit
{
    // 当てたレーサー（分からなければNone。ログ用）。
    public int AttackerId;

    public int TargetId;

    public Vector3 PushDirection;

    public float Closeness;

    public bool HitShell;

    public float AttackerForwardSpeed;

    public EBoostHitResult PredictedResult;
}

// 妨害弾を撃った（撃ったレーサーの担当の機械 → 全員）。受け取った機械は、同じ弾を自分のところに作る。
public struct NetworkJammerFire
{
    public int ShooterId;

    // 狙っているレーサー（リングを狙う弾ではNone）。
    public int TargetId;

    // 弾の種類（JammerTypeProfileのアセットの名前。PlayerとCPUで発射台の種類の並びが違うことがあるので、名前で通じる）。
    public string TypeName;

    // 弾が出た位置と向き。
    public Vector3 Position;

    public Vector3 Direction;

    // リングを狙う弾か。trueなら、RingPositionのリングを狙う。
    public bool TargetsRing;

    public Vector3 RingPosition;
}

// 妨害弾が当たった結果（当てられたレーサーの担当の機械 → 撃ったレーサーの担当の機械）。撃った側の演出・ゲージに使う。
public struct NetworkJammerResult
{
    public int ShooterId;

    public string TypeName;

    public EJammerHitResult Result;
}

// 一度きりの演出（状態のフラグでは伝わらないもの）。
public enum ENetworkRacerEvent : byte
{
    // シールドで防いだ（シールドが砕ける）。
    ShieldBlocked = 0,

    // 妨害弾を撃ち始めた（体の攻撃モーションを始める。弾はこの後、JammerProfileのFire Delay秒後に出て、別に届く）。
    JammerFireStarted = 1,
}
