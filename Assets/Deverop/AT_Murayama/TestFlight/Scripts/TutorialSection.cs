using System;
using UnityEngine;

namespace AT_Murayama.TestFlight
{
    // チュートリアルの1区間の設定。コース（CourseSpline）上の距離で、スタートとゴールを決める。
    // 説明は「細かい説明（区間の最初の1回だけ）→ 簡単な説明（やり直しのときはここから）」の順に出す。
    [Serializable]
    public sealed class TutorialSection
    {
        [Tooltip("インスペクター・ログ用の名前")]
        [SerializeField] private string _name = "区間";

        [Tooltip("区間の種類")]
        [SerializeField] private ETutorialSectionKind _kind = ETutorialSectionKind.MoveLateral;

        [Tooltip("区間のスタート（コースの始点からの距離 m）。暗転モード・やり直しのときは、ここへ置き直す")]
        [SerializeField, Min(0f)] private float _startDistance;

        [Tooltip("区間のゴール（コースの始点からの距離 m）。プレイヤーがここに着いたら成功")]
        [SerializeField, Min(0f)] private float _goalDistance = 500f;

        [Tooltip("細かい説明（区間の最初に1回だけ、画面上部に出す）")]
        [SerializeField, TextArea(2, 5)] private string _detailedText;

        [Tooltip("簡単な説明（細かい説明の後と、やり直しのときに出す。走っている間も出し続ける）")]
        [SerializeField, TextArea(1, 3)] private string _shortText;

        [Tooltip("細かい説明の読み上げ（任意）。設定すると、細かい説明を出すときに再生し、説明はこの長さ以上出す")]
        [SerializeField] private AudioClip _voiceClip;

        [Header("この区間で使える能力（移動はいつでも使える）")]
        [SerializeField] private bool _allowBoost;
        [SerializeField] private bool _allowShield;
        [SerializeField] private bool _allowJammer;

        [Header("NPC（ブースト・妨害弾・シールドの区間だけ使う）")]
        [Tooltip("区間のスタートでのNPCの位置。プレイヤーからの距離（m）。＋で前、－で後ろ")]
        [SerializeField] private float _npcOffset;

        [Tooltip("NPCの最高速度の倍率（0～1）。NPCが速すぎるときに下げる")]
        [SerializeField, Range(0f, 1f)] private float _npcSpeedMultiplier = 1f;

        [Tooltip("NPCが撃つ妨害弾の数（0なら撃たない）。弾が残っていないときは回復を待ってから撃つ")]
        [SerializeField, Min(0)] private int _npcShotCount;

        [Tooltip("走り出してから、NPCが最初の妨害弾を撃つまでの秒数")]
        [SerializeField, Min(0f)] private float _npcFirstShotDelay = 2f;

        [Tooltip("NPCが妨害弾を撃つ最短の間隔（秒）。下の「シールドの回復を待つ」がONなら、その待ちも足される")]
        [SerializeField, Min(0f)] private float _npcShotInterval = 2.5f;

        [Tooltip("ONなら、プレイヤーのシールドが防いだ後の使えない時間（ShieldProfile の Broken Duration）が終わり、さらに下の秒数たつまで、次の妨害弾を撃たない。" +
                 "防いだ直後に次の弾が来て、どうしても防げなくなるのを防ぐ")]
        [SerializeField] private bool _npcWaitShieldRecovery = true;

        [Tooltip("プレイヤーのシールドがまた使えるようになってから、次の妨害弾を狙い始めるまでの秒数（シールドを押し直す余裕）")]
        [SerializeField, Min(0f)] private float _npcShotDelayAfterShieldRecovery = 1.5f;

        [Tooltip("NPCが狙い始めて（妨害弾の警告を出して）から、実際に撃つまでの秒数。0なら撃った瞬間に警告を出す。" +
                 "弾は速く、撃ってから届くまでが短いので、反応する時間をここで作る（トラッキング入力では長めにする）")]
        [SerializeField, Min(0f)] private float _npcWarningLeadTime = 1.5f;

        public TutorialSection()
        {
        }

        public TutorialSection(string name, ETutorialSectionKind kind, float startDistance, float goalDistance, string detailedText, string shortText,
            bool allowBoost, bool allowShield, bool allowJammer)
        {
            _name = name;
            _kind = kind;
            _startDistance = startDistance;
            _goalDistance = goalDistance;
            _detailedText = detailedText;
            _shortText = shortText;
            _allowBoost = allowBoost;
            _allowShield = allowShield;
            _allowJammer = allowJammer;
        }

        public string Name => _name;

        public ETutorialSectionKind Kind => _kind;

        public float StartDistance => _startDistance;

        public float GoalDistance => _goalDistance;

        public string DetailedText => _detailedText;

        public string ShortText => _shortText;

        public AudioClip VoiceClip => _voiceClip;

        public bool AllowBoost => _allowBoost;

        public bool AllowShield => _allowShield;

        public bool AllowJammer => _allowJammer;

        public float NpcOffset => _npcOffset;

        public float NpcSpeedMultiplier => _npcSpeedMultiplier;

        public int NpcShotCount => _npcShotCount;

        public float NpcFirstShotDelay => _npcFirstShotDelay;

        public float NpcShotInterval => _npcShotInterval;

        public bool NpcWaitShieldRecovery => _npcWaitShieldRecovery;

        public float NpcShotDelayAfterShieldRecovery => _npcShotDelayAfterShieldRecovery;

        public float NpcWarningLeadTime => _npcWarningLeadTime;

        // NPCが妨害弾を撃つ区間か。
        public bool NpcShoots => UsesNpc && _npcShotCount > 0;

        // NPCを使う区間（ブースト・妨害弾・シールド）か。
        public bool UsesNpc => _kind == ETutorialSectionKind.Boost || _kind == ETutorialSectionKind.Jammer || _kind == ETutorialSectionKind.Shield;

        // NPCの設定を入れる（既定の区間を作るとき用）。
        public TutorialSection WithNpc(float offset, int shotCount = 0, float firstShotDelay = 2f, float shotInterval = 2.5f, float speedMultiplier = 1f)
        {
            _npcOffset = offset;
            _npcShotCount = shotCount;
            _npcFirstShotDelay = firstShotDelay;
            _npcShotInterval = shotInterval;
            _npcSpeedMultiplier = speedMultiplier;
            return this;
        }

        // シールドの回復を待つかどうかを入れる。
        public TutorialSection WithShieldRecoveryWait(bool wait, float delayAfterRecovery)
        {
            _npcWaitShieldRecovery = wait;
            _npcShotDelayAfterShieldRecovery = Mathf.Max(0f, delayAfterRecovery);
            return this;
        }

        // 警告を先に出す秒数を入れる。
        public TutorialSection WithWarningLead(float leadTime)
        {
            _npcWarningLeadTime = Mathf.Max(0f, leadTime);
            return this;
        }

        // スタートの距離を変える（推奨の並びを入れるとき用）。
        public void SetStartDistance(float startDistance)
        {
            _startDistance = Mathf.Max(0f, startDistance);
        }

        // ゴールの距離を変える（推奨値を入れるとき用）。
        public void SetGoalDistance(float goalDistance)
        {
            _goalDistance = Mathf.Max(0f, goalDistance);
        }

        // 移動の区間（障害物をよける区間）か。
        public bool IsMovementSection => _kind == ETutorialSectionKind.MoveLateral || _kind == ETutorialSectionKind.MoveVertical;
    }
}
