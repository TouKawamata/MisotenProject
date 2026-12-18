namespace AT_Murayama.TestFlight
{
    // チュートリアルの区間の種類。成功・失敗の判定や、後の工程で置くもの（障害物・NPC）の決め方に使う。
    public enum ETutorialSectionKind
    {
        // 左右に動いて障害物をよける
        MoveLateral,

        // 上下に動いて障害物をよける
        MoveVertical,

        // ブーストで前のNPCを追い抜く
        Boost,

        // 妨害弾を前のNPCに当てて追い抜く
        Jammer,

        // 後ろのNPCが撃つ妨害弾をシールドで防ぐ
        Shield
    }

    // 区間と区間のつなぎ方。
    public enum ETutorialTransitionMode
    {
        // 暗転して、次の区間のスタートへ置き直す
        Blackout,

        // 暗転せず、一本道をそのまま次の区間まで飛ぶ（次の区間のスタートに着いたら、止めて説明する）
        Seamless
    }

    // 障害物が塞ぐ側（コースの断面で見て、どちら側を塞ぐか。反対側が通り道になる）。
    public enum ETutorialObstacleSide
    {
        Left,
        Right,
        Up,
        Down
    }

    // 移動の区間（左右・上下）で障害物に当たったときの扱い。
    public enum ETutorialFailureMode
    {
        // 暗転して、区間のスタートからやり直す（仕様書どおり）
        BlackoutRestart,

        // 暗転もやり直しもしない（障害物が体を止めるので、ゴールに着いたら成功）
        NoRestart
    }

    // NPCが妨害弾を撃つ区間（シールド）で、プレイヤーに妨害弾が当たったときの扱い。
    public enum ETutorialJammerHitRule
    {
        // 1発でも当たったら、その場で失敗にする（暗転してやり直し）
        FailOnFirstHit,

        // 1発までは当たってもよい（2発目で失敗）
        AllowOneHit
    }
}
