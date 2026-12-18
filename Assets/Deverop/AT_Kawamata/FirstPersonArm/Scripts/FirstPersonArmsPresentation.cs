using UnityEngine;

// 1人称の腕の演出の窓口。PlayerプレハブのMain Cameraの子（FirstPersonArms.prefab）に付け、レーサーの状態を見て腕を動かす。
// ・アタック（左腕）：妨害弾の構えの間に、クリップの突き出しの部分だけを発射の進み（JammerLauncher.FireProgress）に合わせて再生する。
//   突き出し切った瞬間に、手の少し前（Muzzle Position）から本弾が出る。少し止めてから引っ込める。スタンなどで発射をやめたら、そのまま引っ込める
// ・シールド（右腕）：張っている間は構えたポーズで止め、消えたら逆再生して引っ込める
// ブースト中は視野角が広がり、そのままだと腕が細く映って肩の切り口まで見えるので、腕を縦横に広げて、いつも同じ見え方にする。
// アタックの腕は、視野角の狭いカメラ（Maya）で決めた見え方に合わせるため、同じ仕組みでその視野角（Attack Field Of View）の見え方にする。
// 腕はPlayerプレハブのカメラの子にだけあり、CPU・通信相手の代役（RemoteRacer）には無いので、画面に映るのは自分の腕だけ。
public class FirstPersonArmsPresentation : MonoBehaviour
{
    private enum EAttackState
    {
        Idle,
        Thrusting,
        Extended,
        Retracting
    }

    [SerializeField] private RacerManagerBase _racer;

    [Tooltip("腕の位置を合わせたときのカメラの視野角（度）。これより広がっても、腕はこの視野角のときと同じ見え方にする")]
    [Range(1f, 179f)]
    [SerializeField] private float _referenceFieldOfView = 70f;

    [Header("アタック")]
    [SerializeField] private FirstPersonArm _attackArm;

    [Tooltip("アタックの腕の親。縦横の大きさを変えて、下の視野角の見え方にする")]
    [SerializeField] private Transform _attackView;

    [Tooltip("アタックの腕だけ、この視野角（縦。度）のカメラで見た形に映す。小さいほど遠近感が弱くなる。34.3はMayaの標準のカメラ")]
    [Range(1f, 179f)]
    [SerializeField] private float _attackFieldOfView = 34.3f;

    [Tooltip("アタックのクリップで、突き出し始める時刻（秒）。ここより前（溜め）は再生しない。クリップの最後が、弾を放つ瞬間になる。元の速さで再生するには、ここから最後までの長さを、PlayerのJammer LauncherのFire Delay Overrideと同じにする")]
    [Min(0f)]
    [SerializeField] private float _thrustStartTime = 0.7917f;

    [Tooltip("弾を出す位置。Muzzle Positionに合わせて動かす")]
    [SerializeField] private Transform _muzzle;

    [Tooltip("弾を出す位置（カメラから見た右・上・前。m）。手の少し前にする。弾の半径（約1m）の分も離さないと、手に重なる")]
    [SerializeField] private Vector3 _muzzlePosition = new Vector3(-1.4f, -0.35f, 2.6f);

    [Tooltip("弾を放ってから、引っ込め始めるまでの秒数")]
    [Min(0f)]
    [SerializeField] private float _extendedDuration = 0.2f;

    [Tooltip("腕を引っ込める秒数")]
    [Min(0.01f)]
    [SerializeField] private float _retractDuration = 0.15f;

    [Header("シールド")]
    [SerializeField] private FirstPersonArm _guardArm;

    [Tooltip("ガードのクリップを始める時刻（秒）。始めの方は腕が画面の外にあるので飛ばす")]
    [Min(0f)]
    [SerializeField] private float _guardStartTime = 0.2f;

    [Tooltip("ガードを構える再生速度（倍）")]
    [Min(0.1f)]
    [SerializeField] private float _guardRaiseSpeed = 2f;

    [Tooltip("ガードを解く再生速度（倍。逆再生）")]
    [Min(0.1f)]
    [SerializeField] private float _guardLowerSpeed = 3f;

    private JammerLauncher _launcher;
    private PlayerFlightController _flightController;
    private Camera _camera;
    private EAttackState _attackState = EAttackState.Idle;
    private float _attackTime;

    // 左腕の下げ具合（0：出ている～1：画面の外）。
    private float _attackLowered = 1f;
    private float _guardTime;
    private bool _isGuardVisible;

    private void Awake()
    {
        if (_racer == null || _attackArm == null || _guardArm == null || _attackView == null || _muzzle == null)
        {
            Debug.LogError("FirstPersonArmsPresentation: Racer / Attack Arm / Guard Arm / Attack View / Muzzle が未設定です", this);
            enabled = false;
            return;
        }

        _camera = GetComponentInParent<Camera>();
        _launcher = _racer.JammerLauncher;
        if (_launcher != null)
        {
            _launcher.Fired += OnFired;
            _launcher.Muzzle = _muzzle;
        }

        _flightController = _racer.FlightController;
        if (_flightController != null)
        {
            _flightController.StateReset += HideAll;
        }
    }

    private void OnDestroy()
    {
        if (_launcher != null)
        {
            _launcher.Fired -= OnFired;
            _launcher.Muzzle = null;
        }

        if (_flightController != null)
        {
            _flightController.StateReset -= HideAll;
        }
    }

    // レーサーのTick（Update）の後に、その結果を見て動かす。ポーズ中はdeltaTimeが0なので止まる。
    private void LateUpdate()
    {
        // ゴール後は発射台のTickが止まり、構えが残ったままになるので、ここで消す（ゴールの演出は同じカメラで撮る）。
        if (_racer.IsFinished)
        {
            HideAll();
            return;
        }

        ApplyFieldOfView();
        UpdateMuzzle(Time.deltaTime);
        UpdateAttack(Time.deltaTime);
        UpdateGuard(Time.deltaTime);
    }

    private void ApplyFieldOfView()
    {
        float referenceTangent = Mathf.Tan(_referenceFieldOfView * 0.5f * Mathf.Deg2Rad);
        float attackScale = referenceTangent / Mathf.Tan(_attackFieldOfView * 0.5f * Mathf.Deg2Rad);
        _attackView.localScale = new Vector3(attackScale, attackScale, 1f);

        if (_camera != null)
        {
            float scale = Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / referenceTangent;
            transform.localScale = new Vector3(scale, scale, 1f);
        }
    }

    // 弾は次のフレームの、機体とカメラが進む前に作られる。そのままだと進んだ分だけ手前（手の中やカメラの中）に出るので、その分を先に足しておく。
    private void UpdateMuzzle(float deltaTime)
    {
        _muzzle.localPosition = _muzzlePosition + transform.InverseTransformVector(_racer.Velocity * deltaTime);
    }

    private void UpdateAttack(float deltaTime)
    {
        if (_launcher != null && _launcher.IsFirePending)
        {
            _attackState = EAttackState.Thrusting;
            _attackTime = Mathf.Lerp(_thrustStartTime, _attackArm.ClipLength, _launcher.FireProgress);
            _attackLowered = 0f;
            _attackArm.Show(_attackTime, 0f);
            return;
        }

        switch (_attackState)
        {
            // 弾を出さずに構えが終わった（スタンした・標的がいなくなった）。
            case EAttackState.Thrusting:
                _attackState = EAttackState.Retracting;
                break;

            case EAttackState.Extended:
                _attackTime += deltaTime;
                _attackArm.Show(_attackTime, 0f);
                if (_attackTime >= _attackArm.ClipLength + _extendedDuration)
                {
                    _attackState = EAttackState.Retracting;
                }

                break;

            case EAttackState.Retracting:
                _attackLowered = Mathf.MoveTowards(_attackLowered, 1f, deltaTime / _retractDuration);
                if (_attackLowered >= 1f)
                {
                    _attackArm.Hide();
                    _attackState = EAttackState.Idle;
                    break;
                }

                _attackArm.Show(_attackTime, _attackLowered);
                break;
        }
    }

    // 弾が出た瞬間。突き出し切ったポーズにして、少しの間止める。
    private void OnFired(JammerTypeProfile type)
    {
        _attackTime = _attackArm.ClipLength;
        _attackLowered = 0f;
        _attackState = EAttackState.Extended;
    }

    private void UpdateGuard(float deltaTime)
    {
        if (_racer.IsShielding)
        {
            if (!_isGuardVisible)
            {
                _isGuardVisible = true;
                _guardTime = _guardStartTime;
            }

            _guardTime = Mathf.Min(_guardTime + deltaTime * _guardRaiseSpeed, _guardArm.ClipLength);
            _guardArm.Show(_guardTime, 0f);
            return;
        }

        if (!_isGuardVisible)
        {
            return;
        }

        _guardTime -= deltaTime * _guardLowerSpeed;
        if (_guardTime <= _guardStartTime)
        {
            HideGuard();
            return;
        }

        _guardArm.Show(_guardTime, 0f);
    }

    private void HideGuard()
    {
        _isGuardVisible = false;
        _guardArm.Hide();
    }

    private void HideAll()
    {
        _attackArm.Hide();
        _attackLowered = 1f;
        _attackState = EAttackState.Idle;
        HideGuard();
    }
}
