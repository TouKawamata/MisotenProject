using UnityEngine;

// 1人称の腕の演出の窓口。PlayerプレハブのMain Cameraの子（FirstPersonArms.prefab）に付け、レーサーの状態を見て腕と溜め弾を動かす。
// ・アタック（左腕）：妨害弾の構えの間、溜めのモーションを発射の進み（JammerLauncher.FireProgress）に合わせて再生し、溜め弾を育てる。
//   弾が出たら突き出しの残りを再生して引っ込める。スタンなどで発射をやめたら、そのまま引っ込める
// ・シールド（右腕）：張っている間は構えたポーズで止め、消えたら逆再生して引っ込める
// ブースト中は視野角が広がり、そのままだと腕が細く映って肩の切り口まで見えるので、腕を縦横に広げて、いつも同じ見え方にする。
// 腕はPlayerプレハブのカメラの子にだけあり、CPU・通信相手の代役（RemoteRacer）には無いので、画面に映るのは自分の腕だけ。
public class FirstPersonArmsPresentation : MonoBehaviour
{
    private enum EAttackState
    {
        Idle,
        Charging,
        Releasing,
        Retracting
    }

    [SerializeField] private RacerManagerBase _racer;

    [Tooltip("腕の位置を合わせたときのカメラの視野角（度）。これより広がっても、腕はこの視野角のときと同じ見え方にする")]
    [Range(1f, 179f)]
    [SerializeField] private float _referenceFieldOfView = 70f;

    [Header("アタック")]
    [SerializeField] private FirstPersonArm _attackArm;

    [SerializeField] private JammerChargeView _charge;

    [Tooltip("アタックのクリップで、弾を放つ時刻（秒）。溜めが終わって前に突き出す途中にする")]
    [Min(0f)]
    [SerializeField] private float _releaseTime = 0.83f;

    [Tooltip("突き出し切ってから、引っ込め始めるまでの秒数")]
    [Min(0f)]
    [SerializeField] private float _extendedDuration = 0.05f;

    [Tooltip("溜め始めに、腕を画面の外から出す秒数")]
    [Min(0.01f)]
    [SerializeField] private float _appearDuration = 0.12f;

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
        if (_racer == null || _attackArm == null || _guardArm == null || _charge == null)
        {
            Debug.LogError("FirstPersonArmsPresentation: Racer / Attack Arm / Guard Arm / Charge が未設定です", this);
            enabled = false;
            return;
        }

        _camera = GetComponentInParent<Camera>();
        _launcher = _racer.JammerLauncher;
        if (_launcher != null)
        {
            _launcher.Fired += OnFired;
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
        UpdateAttack(Time.deltaTime);
        UpdateGuard(Time.deltaTime);
    }

    private void ApplyFieldOfView()
    {
        if (_camera == null)
        {
            return;
        }

        float scale = Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(_referenceFieldOfView * 0.5f * Mathf.Deg2Rad);
        transform.localScale = new Vector3(scale, scale, 1f);
    }

    private void UpdateAttack(float deltaTime)
    {
        if (_launcher != null && _launcher.IsFirePending)
        {
            if (_attackState != EAttackState.Charging)
            {
                BeginCharge();
            }

            float progress = _launcher.FireProgress;
            _attackTime = progress * _releaseTime;
            _attackLowered = Mathf.MoveTowards(_attackLowered, 0f, deltaTime / _appearDuration);
            _attackArm.Show(_attackTime, _attackLowered);
            _charge.UpdateCharge(progress, _launcher.ProjectileScale, deltaTime);
            return;
        }

        switch (_attackState)
        {
            // 弾を出さずに構えが終わった（スタンした・標的がいなくなった）。
            case EAttackState.Charging:
                EndCharge();
                _attackState = EAttackState.Retracting;
                break;

            case EAttackState.Releasing:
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

    private void BeginCharge()
    {
        _attackState = EAttackState.Charging;
        _charge.Show();
        _launcher.Muzzle = _charge.transform;
    }

    private void EndCharge()
    {
        _charge.Hide();
        if (_launcher != null)
        {
            _launcher.Muzzle = null;
        }
    }

    // 弾が出た瞬間。溜め弾と同じ位置・大きさで本弾が出ているので、溜め弾を消して入れ替える。
    private void OnFired(JammerTypeProfile type)
    {
        EndCharge();
        _attackTime = _releaseTime;
        _attackLowered = 0f;
        _attackState = EAttackState.Releasing;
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
        EndCharge();
        _attackArm.Hide();
        _attackLowered = 1f;
        _attackState = EAttackState.Idle;
        HideGuard();
    }
}
