using UnityEngine;

// 段階2：プレイヤー同士のやりとりで送るメッセージの中身。どれも「送った人のPC → サーバー → もう1人のPC」と中継する。
// 当たりを決めるPC：ブーストの体当たりは当てた側、妨害弾は当てられた側。効果は、いつも当てられた側のPCが自分のPlayerにかける。

// ブーストの体当たり（当てた側 → 当てられた側）。BoostHitInfoの中身と、当てた側が予測した結果（ずれたかをログで見るため）。
public struct NetworkBoostHit
{
    public Vector3 PushDirection;

    public float Closeness;

    public bool HitShell;

    public float AttackerForwardSpeed;

    public EBoostHitResult PredictedResult;
}

// 妨害弾を撃った（撃った側 → もう1人）。受け取った側は、同じ弾を自分のPCに作る。
public struct NetworkJammerFire
{
    // 撃った弾の種類（JammerLauncher.Typesの番号。2台とも同じPlayerのプレハブなので、番号で通じる）。
    public int TypeIndex;

    // 弾が出た位置と向き。
    public Vector3 Position;

    public Vector3 Direction;

    // リングを狙う弾か。trueなら、RingPositionのリングを狙う。falseなら、受け取った側のPlayerを狙う。
    public bool TargetsRing;

    public Vector3 RingPosition;
}

// 妨害弾が当たった結果（当てられた側 → 撃った側）。撃った側の演出・ゲージに使う。
public struct NetworkJammerResult
{
    public int TypeIndex;

    public EJammerHitResult Result;
}

// 一度きりの演出（状態のフラグでは伝わらないもの）。
public enum ENetworkRacerEvent : byte
{
    // シールドで防いだ（シールドが砕ける）。
    ShieldBlocked = 0,
}
