using System;
using System.Collections.Generic;
using UnityEngine;

namespace AT_Murayama.TestFlight
{
    // チュートリアルのNPC。CPUのプレハブ（CPUManager）の同じGameObjectに付ける。1体を、ブースト・妨害弾・シールドの区間で使い回す。
    // ・入力：Awakeで CPUManager.SetInputSource に台本の入力（TutorialNpcInput）を渡す（既存のCPUの判断は使わない）
    // ・走らせる（Activate）：区間のスタートに置き直し、速度の倍率・妨害弾の予定を決めて、見えるようにする
    // ・止めておく（Park）：プレイヤーの後ろに置いて最高速度を0にし、見えなくする（移動の区間の間）
    // 速度の倍率・停止は、コースギミックと同じ窓口（IGimmickRacer.Effects）でかける（置き直しで消えるので、置き直しの後にかける）。
    // 警告：撃つ前に狙い始めたとき（狙う時間が0なら撃ったとき）に ShotWarning、狙うのをやめたときに ShotWarningCanceled、
    //   弾がレーサーに届いたときに ShotLanded を知らせる（チュートリアルの妨害弾の警告に使う）。
    // 実行順：GameLifetimeScope（-5000）より先に入力を渡し、CPUManagerの初期化で「入力が未設定」の警告が出ないようにする。
    [DefaultExecutionOrder(-6000)]
    [RequireComponent(typeof(CPUManager))]
    public sealed class TutorialNpc : MonoBehaviour
    {
        [SerializeField] private CPUManager _cpu;

        [Tooltip("止めている間（移動の区間）は見えなくする")]
        [SerializeField] private bool _hideWhileParked = true;

        private readonly TutorialNpcInput _input = new TutorialNpcInput();
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<bool> _rendererStates = new List<bool>();
        private bool _isHidden;
        private bool _usesAim;

        // NPCが妨害弾を撃ったとき。
        public event Action JammerFired;

        // プレイヤーに警告を出すとき（狙い始めた。狙う時間が0なら撃ったとき）。
        public event Action ShotWarning;

        // 狙うのをやめた（撃たなかった）。出した警告を取り消す。
        public event Action ShotWarningCanceled;

        // NPCの撃った妨害弾がレーサーに届いたとき（当たった・シールドで防がれた）。外れて消えたときは来ない。
        public event Action<EJammerHitResult> ShotLanded;

        public CPUManager Cpu => _cpu;

        public bool IsParked { get; private set; }

        public TutorialNpcInput Input => _input;

        private void Awake()
        {
            if (_cpu == null)
            {
                _cpu = GetComponent<CPUManager>();
            }

            _cpu.SetInputSource(_input);
            GetComponentsInChildren(true, _renderers);

            if (_cpu.JammerLauncher != null)
            {
                _cpu.JammerLauncher.Fired += OnJammerFired;
            }

            _cpu.JammerLanded += OnJammerLanded;
            _input.AimStarted += OnAimStarted;
            _input.AimCanceled += OnAimCanceled;
        }

        private void OnDestroy()
        {
            if (_cpu != null && _cpu.JammerLauncher != null)
            {
                _cpu.JammerLauncher.Fired -= OnJammerFired;
            }

            if (_cpu != null)
            {
                _cpu.JammerLanded -= OnJammerLanded;
            }

            _input.AimStarted -= OnAimStarted;
            _input.AimCanceled -= OnAimCanceled;
        }

        // 区間で走らせる。shieldWatchTarget：シールドの回復を待つ相手（null なら待たない）。aimDuration：狙い始めてから撃つまでの秒数（警告を先に出す時間）。
        public void Activate(Vector3 position, Quaternion rotation, float speedMultiplier, int shotCount, float firstShotDelay, float shotInterval,
            RacerManagerBase shieldWatchTarget = null, float shieldRecoveryDelay = 0f, float aimDuration = 0f)
        {
            _cpu.PlaceAt(position, rotation);
            IRacerEffects effects = ((IGimmickRacer)_cpu).Effects;
            if (speedMultiplier < 1f)
            {
                effects.SetMaxSpeedMultiplier(this, speedMultiplier, RacerEffects.UntilRemoved);
            }

            JammerLauncher launcher = _cpu.JammerLauncher;
            if (launcher != null)
            {
                launcher.ResetAmmo();
                SelectShieldBlockableType(launcher);
            }

            if (shotCount > 0)
            {
                _usesAim = aimDuration > 0f;
                _input.BeginShooting(shotCount, firstShotDelay, shotInterval, shieldWatchTarget, shieldRecoveryDelay, aimDuration);
            }
            else
            {
                _input.StopShooting();
            }

            SetHidden(false);
            IsParked = false;
        }

        // 止めておく（区間の外）。
        public void Park(Vector3 position, Quaternion rotation)
        {
            _cpu.PlaceAt(position, rotation);
            ((IGimmickRacer)_cpu).Effects.SetMaxSpeedMultiplier(this, 0f, RacerEffects.UntilRemoved);
            _input.StopShooting();
            SetHidden(_hideWhileParked);
            IsParked = true;
        }

        private void OnJammerFired(JammerTypeProfile type)
        {
            _input.OnFired();
            JammerFired?.Invoke();
            if (!_usesAim)
            {
                ShotWarning?.Invoke();
            }
        }

        private void OnAimStarted()
        {
            ShotWarning?.Invoke();
        }

        private void OnAimCanceled()
        {
            ShotWarningCanceled?.Invoke();
        }

        private void OnJammerLanded(JammerTypeProfile type, EJammerHitResult result)
        {
            ShotLanded?.Invoke(result);
        }

        // シールドで防げる、レーサーを狙う種類を選ぶ（シールドの区間で、防げない弾を撃たないように）。
        private static void SelectShieldBlockableType(JammerLauncher launcher)
        {
            JammerTypeProfile current = launcher.CurrentType;
            if (current != null && current.CanBeBlockedByShield && !current.TargetsRing)
            {
                return;
            }

            for (int i = 0; i < launcher.Types.Count; i++)
            {
                JammerTypeProfile type = launcher.Types[i];
                if (type != null && type.CanBeBlockedByShield && !type.TargetsRing)
                {
                    launcher.SelectType(i);
                    return;
                }
            }

            Debug.LogWarning("TutorialNpc: シールドで防げる妨害弾の種類が、発射台にありません", launcher);
        }

        // 見えなくするときは、元の表示の状態を覚えておき、見せるときに戻す（シールドの殻など、普段は隠れているものを出さないため）。
        private void SetHidden(bool hidden)
        {
            if (hidden == _isHidden)
            {
                return;
            }

            if (hidden)
            {
                _rendererStates.Clear();
                foreach (Renderer target in _renderers)
                {
                    _rendererStates.Add(target != null && target.enabled);
                    if (target != null)
                    {
                        target.enabled = false;
                    }
                }
            }
            else
            {
                for (int i = 0; i < _renderers.Count && i < _rendererStates.Count; i++)
                {
                    if (_renderers[i] != null)
                    {
                        _renderers[i].enabled = _rendererStates[i];
                    }
                }
            }

            _isHidden = hidden;
        }
    }
}
