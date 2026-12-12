using System;
using UnityEngine;

namespace AT_Murayama.TestFlight
{
    // チュートリアルのNPCの入力（台本）。CPUManager.SetInputSource で渡す（既存のCPUの判断は使わない）。
    // 移動・ブースト・シールドはしない（コースの中央へ戻りながら、まっすぐ飛ぶ）。
    // 撃つ予定があるときだけ、決めた秒数の後から、決めた最短の間隔で妨害弾を撃つ。
    // 撃てるのは、自分より順位が上の相手がいるとき（妨害弾は順位が上の相手を狙うため）で、発射台が撃てる状態のときだけ。
    // 撃った数は、発射台が実際に撃ったとき（JammerLauncher.Fired）に TutorialNpc から OnFired で数える（撃てなかった押下は数えない）。
    //
    // シールドの回復を待つ：見張る相手（プレイヤー）を渡すと、その相手のシールドが「防いだ後の使えない時間」の間と、
    // 使えるようになってから決めた秒数の間は撃たない。シールドの使えない時間（ShieldProfile）が変わっても、自動で合う。
    //
    // 狙う（予告）：撃てる状態になったら、すぐには撃たず「狙う」に入って AimStarted を出し、決めた秒数の後に撃つ。
    // 警告を撃つ前に出して、反応する時間を作るため（弾は速く、撃ってから届くまでが短い。トラッキング入力では特に間に合わない）。
    // 狙っている間に撃てなくなったら（自分が1位になった・止めた）、AimCanceled を出してやめる。
    public sealed class TutorialNpcInput : ICpuRaceInput
    {
        private int _shotsRemaining;
        private float _shotTimer;
        private float _shotInterval;
        private RacerManagerBase _shieldWatchTarget;
        private float _shieldRecoveryDelay;
        private float _shieldReadyTimer;
        private float _aimDuration;
        private float _aimTimer;
        private bool _isAiming;

        // 狙い始めた（この後、決めた秒数で撃つ）。
        public event Action AimStarted;

        // 狙うのをやめた（撃たなかった）。
        public event Action AimCanceled;

        public Vector2 Move => Vector2.zero;

        public bool BoostPressed => false;

        public bool BoostHeld => false;

        public bool ShieldPressed => false;

        public bool ShieldHeld => false;

        public bool JammerPressed { get; private set; }

        // まだ撃つ予定の数。
        public int ShotsRemaining => _shotsRemaining;

        // 狙っているか（確認用の表示）。
        public bool IsAiming => _isAiming;

        // 見張っている相手のシールドの回復を待っているか（確認用の表示）。
        public bool IsWaitingForShieldRecovery =>
            _shotsRemaining > 0 && !_isAiming && _shieldWatchTarget != null && (_shieldWatchTarget.ShieldBrokenRemainingTime > 0f || _shieldReadyTimer > 0f);

        // shieldWatchTarget：シールドの回復を待つ相手（null なら待たない）。shieldRecoveryDelay：回復してから狙い始めるまでの秒数。
        // aimDuration：狙い始めてから撃つまでの秒数（警告を先に出す時間。0なら狙わずに撃つ）。
        public void BeginShooting(int shotCount, float firstShotDelay, float shotInterval, RacerManagerBase shieldWatchTarget = null, float shieldRecoveryDelay = 0f,
            float aimDuration = 0f)
        {
            CancelAim();
            _shotsRemaining = Mathf.Max(0, shotCount);
            _shotTimer = Mathf.Max(0f, firstShotDelay);
            _shotInterval = Mathf.Max(0f, shotInterval);
            _shieldWatchTarget = shieldWatchTarget;
            _shieldRecoveryDelay = Mathf.Max(0f, shieldRecoveryDelay);
            _shieldReadyTimer = 0f;
            _aimDuration = Mathf.Max(0f, aimDuration);
            JammerPressed = false;
        }

        public void StopShooting()
        {
            CancelAim();
            _shotsRemaining = 0;
            _shieldWatchTarget = null;
            _shieldReadyTimer = 0f;
            JammerPressed = false;
        }

        // 発射台が実際に撃ったとき。
        public void OnFired()
        {
            if (_shotsRemaining > 0)
            {
                _shotsRemaining--;
            }

            _isAiming = false;
            _shotTimer = _shotInterval;
        }

        public void UpdateInput(CPUManager owner, float deltaTime, IReadOnlyRacerData data)
        {
            // 自分より順位が上の相手がいる（＝1位ではない）ときだけ撃てる。
            bool hasTarget = data != null && data.CurrentRank > 1;
            bool canFire = owner != null && owner.CanFireJammer;
            float shieldBrokenRemaining = _shieldWatchTarget != null ? _shieldWatchTarget.ShieldBrokenRemainingTime : 0f;
            Step(deltaTime, hasTarget, canFire, shieldBrokenRemaining);
        }

        // 1フレーム分進める（UpdateInput から呼ぶ。自動テストからも直接呼ぶ）。撃つ（JammerPressed）なら true を返す。
        // hasTarget：狙える相手がいるか（自分が1位でない）。canFire：発射台が撃てるか。
        // shieldBrokenRemaining：見張っている相手のシールドが、また使えるようになるまでの秒数（見張っていなければ0）。
        public bool Step(float deltaTime, bool hasTarget, bool canFire, float shieldBrokenRemaining)
        {
            JammerPressed = false;
            if (_shotsRemaining <= 0)
            {
                return false;
            }

            if (_isAiming)
            {
                if (!hasTarget)
                {
                    CancelAim();
                    return false;
                }

                _aimTimer -= deltaTime;
                if (_aimTimer <= 0f && canFire)
                {
                    JammerPressed = true;
                }

                return JammerPressed;
            }

            _shotTimer -= deltaTime;

            // 防いだ後の使えない間は待ちを満タンに戻し、使えるようになってから数え始める。
            if (shieldBrokenRemaining > 0f)
            {
                _shieldReadyTimer = _shieldRecoveryDelay;
            }
            else if (_shieldReadyTimer > 0f)
            {
                _shieldReadyTimer -= deltaTime;
            }

            if (_shotTimer > 0f || _shieldReadyTimer > 0f || !hasTarget || !canFire)
            {
                return false;
            }

            if (_aimDuration <= 0f)
            {
                JammerPressed = true;
                return true;
            }

            _isAiming = true;
            _aimTimer = _aimDuration;
            AimStarted?.Invoke();
            return false;
        }

        private void CancelAim()
        {
            if (!_isAiming)
            {
                return;
            }

            _isAiming = false;
            AimCanceled?.Invoke();
        }
    }
}
