using UnityEngine;

namespace AT_Murayama.TestFlight
{
    // プレイヤーの入力（RaceInputProvider.Current）を包み、区間ごとに使える能力（ブースト・シールド・妨害弾）を絞る。
    // RaceInputProvider.SetInputSource で差し替えて使う（PlayerManager は毎Tick Current を読み直すので、既存コードの変更は要らない）。
    // 禁止している間も、包んだ入力の値は毎回必ず読む（トラッキング入力が、読まれることで内部の判定を進める場合に備える）。
    // 値を読むだけで、メモリを確保しない。
    public sealed class TutorialInputGate : IRaceInput
    {
        private IRaceInput _inner;

        // 包んでいる元の入力（キーボード／トラッキング）。
        public IRaceInput Inner => _inner;

        public bool AllowMove { get; set; } = true;

        public bool AllowBoost { get; set; } = true;

        public bool AllowShield { get; set; } = true;

        public bool AllowJammer { get; set; } = true;

        public Vector2 Move
        {
            get
            {
                Vector2 move = _inner != null ? _inner.Move : Vector2.zero;
                return AllowMove ? move : Vector2.zero;
            }
        }

        public bool BoostPressed
        {
            get
            {
                bool value = _inner != null && _inner.BoostPressed;
                return AllowBoost && value;
            }
        }

        public bool BoostHeld
        {
            get
            {
                bool value = _inner != null && _inner.BoostHeld;
                return AllowBoost && value;
            }
        }

        public bool ShieldPressed
        {
            get
            {
                bool value = _inner != null && _inner.ShieldPressed;
                return AllowShield && value;
            }
        }

        public bool ShieldHeld
        {
            get
            {
                bool value = _inner != null && _inner.ShieldHeld;
                return AllowShield && value;
            }
        }

        public bool JammerPressed
        {
            get
            {
                bool value = _inner != null && _inner.JammerPressed;
                return AllowJammer && value;
            }
        }

        public void SetInner(IRaceInput inner)
        {
            // 自分自身を包むと無限に呼び合うので、包まない。
            _inner = ReferenceEquals(inner, this) ? _inner : inner;
        }

        public void SetAbilities(bool allowBoost, bool allowShield, bool allowJammer)
        {
            AllowBoost = allowBoost;
            AllowShield = allowShield;
            AllowJammer = allowJammer;
        }
    }
}
