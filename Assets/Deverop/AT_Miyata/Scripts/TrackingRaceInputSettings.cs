using UnityEngine;

// TrackingRaceInputの判定に使う調整用パラメータ。
// 実機（トラッキング＋プレイヤーの旋回性能）を見ながら対面で調整することを想定し、
// 角度やしきい値はInspectorから変更できるようにしている。
[System.Serializable]
public class TrackingRaceInputSettings
{
    [Header("Horizontal（体の左右の傾き）")]
    [Tooltip("この角度（度）の傾きでHorizontalが±1.0に達する")]
    public float maxTiltAngle = 25f;

    [Tooltip("この角度（度）未満の傾きは0として扱う（直立時のノイズ対策）")]
    public float tiltDeadZoneAngle = 2f;

    [Tooltip("1.0で角度に比例（線形）。1より小さいと中間域で早めに値が出やすくなる")]
    [Range(0.3f, 1f)]
    public float tiltResponseCurve = 0.6f;

    [Tooltip("値の変化を滑らかにする時定数（秒）。0で平滑化なし")]
    public float horizontalSmoothingTime = 0.1f;

    [Tooltip("ONで左右の符号を反転する（鏡像設定やカメラ向きに応じた調整用）")]
    public bool invertHorizontal = false;

    [Header("Vertical 上（バンザイ：両手を頭上に上げる）")]
    [Tooltip("低い方の手が鼻よりこの分だけ高くなると、上の入力が出始める（胴の長さに対する比率）")]
    public float raiseStartRatio = 0.1f;

    [Tooltip("低い方の手が鼻よりこの分だけ高くなると、上の入力が1.0になる（胴の長さに対する比率）")]
    public float raiseFullRatio = 0.6f;

    [Header("Vertical 下（しゃがむ。Entryシーンのキャリブレーションが必要）")]
    [Tooltip("直立時（キャリブレーション）からこの分だけ肩が下がるまでは0として扱う（胴の長さに対する比率。立っているときのぶれ対策）")]
    public float crouchDeadZoneRatio = 0.08f;

    [Tooltip("直立時からこの分だけ肩が下がると、下の入力が1.0になる（胴の長さに対する比率）")]
    public float crouchFullRatio = 0.35f;

    [Header("Vertical 共通")]
    [Tooltip("1.0で線形。1より小さいと中間域で早めに値が出やすくなる（上・下の両方に使う）")]
    [Range(0.3f, 1f)]
    public float verticalResponseCurve = 0.6f;

    [Tooltip("上下の値の変化を滑らかにする時定数（秒）。0で平滑化なし")]
    public float verticalSmoothingTime = 0.01f;

    [Tooltip("ONで上下の符号を反転する")]
    public bool invertVertical = false;

    [Header("Boost（空手の構え：両手を腰の横で引く）")]
    [Tooltip("判定に使う高さの位置。0で腰（股関節）の高さ、1で肩の高さ（MediaPipeの腰は股関節付近のため、0のままだと腕を下に伸ばしただけで誤検知しやすい）")]
    [Range(0f, 1f)]
    public float boostHeightRatio = 0.5f;

    [Tooltip("手首とboostHeightRatioで決めた高さとの差の許容量（胴の長さに対する比率）")]
    public float boostHeightToleranceRatio = 0.35f;

    [Tooltip("手首と同じ側の腰の水平距離の許容量（胴の長さに対する比率）")]
    public float boostHorizontalToleranceRatio = 0.55f;

    [Header("Shield（片手を胸の前で水平に構える）")]
    [Tooltip("シールドを判定する腕（MediaPipeの左右。通常はプレイヤー本人の左右。実機で逆だったら入れ替える）")]
    public EPoseArm shieldArm = EPoseArm.Right;

    [Tooltip("肩からどれだけ下げた高さを胸の高さとするか（胴の長さに対する比率）")]
    [Range(0f, 0.5f)]
    public float chestHeightOffsetRatio = 0.15f;

    [Tooltip("手首と胸の高さの差の許容量（胴の長さに対する比率）")]
    public float shieldHeightToleranceRatio = 0.3f;

    [Tooltip("肘と手首の高さの差の許容量（腕が水平かどうかの判定。胴の長さに対する比率）")]
    public float shieldForearmLevelToleranceRatio = 0.3f;

    [Tooltip("手首が肘よりも体の中心側にどれだけ寄っていれば良いかのマージン（胴の長さに対する比率）")]
    public float shieldInwardMarginRatio = 0.1f;

    [Tooltip("前腕（肘〜手首）が画面上でこの長さ以上に見えていること（胴の長さに対する比率）。腕を前に突き出したとき（妨害弾）にシールドが出ないようにする")]
    public float shieldMinForearmRatio = 0.3f;

    [Header("Jammer（妨害弾：片手を前に突き出す）")]
    [Tooltip("妨害弾を判定する腕（MediaPipeの左右。通常はプレイヤー本人の左右。実機で逆だったら入れ替える）")]
    public EPoseArm jammerArm = EPoseArm.Left;

    [Tooltip("手首と肩の画面上の距離がこれ以下なら、手首が肩に重なって見えるとみなす（胴の長さに対する比率）")]
    public float jammerWristRadiusRatio = 0.45f;

    [Tooltip("肘と肩の画面上の距離がこれ以下なら、肘が肩に重なって見えるとみなす（胴の長さに対する比率）")]
    public float jammerElbowRadiusRatio = 0.4f;

    [Tooltip("前腕（肘〜手首）の画面上の長さがこれ以下なら、腕がカメラを向いているとみなす（胴の長さに対する比率）。シールドのポーズ（前腕が横を向いて長く見える）で妨害弾が出ないようにする。妨害弾とシールドを同じ腕で判定するときは、shieldMinForearmRatioより小さくすると両方が同時に成立しない")]
    public float jammerMaxForearmRatio = 0.35f;

    [Tooltip("3Dモードのとき、手首が肩より手前（カメラ側）に出ていることも条件にする（2Dモードでは見ない）")]
    public bool jammerUseDepth = true;

    [Tooltip("手首が肩よりこれ以上手前に出ていれば、前に突き出しているとみなす（胴の長さに対する比率。3Dモードのみ）")]
    public float jammerDepthRatio = 0.12f;

    [Tooltip("肩・肘・手首の信頼度のしきい値。腕がカメラを向くと関節が重なって信頼度が下がるので、共通の値より低めにする")]
    [Range(0f, 1f)]
    public float jammerMinVisibility = 0.2f;

    [Tooltip("ポーズがこの秒数続いたら撃つ（腕を振る途中で一瞬重なったときの誤検知対策）")]
    [Min(0f)]
    public float jammerHoldTime = 0.08f;

    [Tooltip("撃った後、腕を戻してこの秒数たったら次を撃てる（突き出したままでは連射しない）")]
    [Min(0f)]
    public float jammerReleaseTime = 0.15f;

    [Header("共通")]
    [Tooltip("この信頼度を下回るランドマークは未検出として扱う")]
    [Range(0f, 1f)]
    public float minVisibility = 0.5f;
}

// ポーズを判定する腕（MediaPipeのランドマークの左右）。
public enum EPoseArm
{
    Left,   // 左腕だけ
    Right,  // 右腕だけ
    Either, // 左右どちらでも可
}
