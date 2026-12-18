using System;
using System.Collections.Generic;
using UnityEngine;

// レーサー（Player／CPU）に関する機能の窓口の共通部分。入力を1回だけ読み、Boost/Shieldの入力をハンドリングし、
// 移動の入力（IRaceInput.Move）とFlightTuningProfileをPlayerFlightControllerへ渡す。
// 入力をどこから受け取るかだけを派生クラスが決める（PlayerManager：RaceInputProvider、CPUManager：CPUの入力）。
// レースの参加者（IRacer）として、Initialize/PlaceAt/TickはRaceManagerから呼び出される。
// ゴール後は入力を無視し、RaceSettingsの秒数が経ったらその場で停止させる（Tickは呼ばれ続ける）。
// ブースト接触は、当てる側（IBoostAttacker → BoostHitDetector）と当てられる側（IBoostHitReceiver）の両方を持つ。
// shild_01の当たり判定は、ブースト中は前方（FrontShell。BoostHitDetectorが付いていて、相手に当てる）、
// シールド中は後方（BackShell。ブースト中の相手から当てられると防ぐ）だけを有効にする。
// 通常の接触（ブーストなし）の食い込みは、RacerContactResolverからIRacerContactBodyとして押し戻される。
// コースギミックとの接触は、飛行のTickの直後にRacerGimmickSensorが判定し、ギミック（CourseGimmickBase）へIGimmickRacerとして自分を渡す。
// ギミック・妨害弾からの時間付きの効果（減速・左右移動が遅い・ブースト禁止・視界反転）はRacerEffectsに集め、最高速度などに掛ける。
// 妨害弾は、当てられる側（IJammerHitReceiver）と、撃つ側（Jammer Launcherが設定されていれば、入力のJammerPressedで撃つ）の両方を持つ。
public abstract class RacerManagerBase : MonoBehaviour, IRacer, IBoostAttacker, IBoostHitReceiver, IRacerContactBody, ICourseGuideOwner, IGimmickRacer, IJammerHitReceiver, IJammerShooter
{
    [SerializeField] private PlayerFlightController _flightController;
    [SerializeField] private BoostController _boost;
    [SerializeField] private ShieldController _shield;

    [Header("慣性設定")]
    [SerializeField] private FlightTuningProfile _defaultProfile;

    [Header("ブースト接触")]
    [Tooltip("ブーストを当てられたときの効果（スタン・横ずれ・無敵など）。PlayerとCPUで同じアセットを使う")]
    [SerializeField] private BoostHitProfile _boostHitProfile;

    [Tooltip("自分のブーストが相手に当たったことを受け取るBoostHitDetector（前方のshild_01の当たり判定に付ける）。未設定なら、自分か子から探す")]
    [SerializeField] private BoostHitDetector _boostHitDetector;

    [Header("shild_01")]
    [Tooltip("前方のshild_01の当たり判定。ブースト中だけ有効にする")]
    [SerializeField] private ShieldShellHitbox _frontShell;

    [Tooltip("後方のshild_01の当たり判定。シールド中だけ有効にする")]
    [SerializeField] private ShieldShellHitbox _backShell;

    [Header("通常の接触")]
    [Tooltip("他のレーサーとの食い込みの計算に使う体のCollider。未設定なら、このGameObjectのColliderを使う")]
    [SerializeField] private Collider _bodyCollider;

    [Header("妨害弾")]
    [Tooltip("妨害弾の発射台。入力のJammerPressed（キーボードはQ）で撃つ。未設定なら撃たない")]
    [SerializeField] private JammerLauncher _jammerLauncher;

    [Header("デバッグ")]
    [SerializeField] private bool _showDebugLogs = true;

    private readonly StunController _stun = new StunController();
    private readonly RacerEffects _effects = new RacerEffects();

    // 体のColliderがCapsuleColliderでなければnull（ギミックの判定をしない）。
    private RacerGimmickSensor _gimmickSensor;

    // 直近のTickでRaceManagerから受け取った、自分の情報。ギミックへIGimmickRacer.Dataとして渡す。
    private IReadOnlyRacerData _data;

    private bool _isInitialized;
    private bool _isFinished;
    private bool _hasCapturedFinishSpeed;
    private float _speedAtFinish;

    // 移動の入力を受け付けない残りの秒数（シールドで防がれてブーストを解除されたとき。検証用）。
    private float _steeringLockTimer;

    // 直近に通知したブースト・シールド・スタンの状態。変化したときだけイベントを出すために持つ。
    private bool _wasBoosting;
    private bool _wasShielding;
    private bool _wasStunned;

    // 以下は演出（BoostPresentation / ShieldPresentation）向けの通知。レーサーは演出を直接触らない。
    public event Action BoostStarted;

    public event Action BoostEnded;

    public event Action ShieldStarted;

    public event Action ShieldEnded;

    // シールドでブースト接触を防いだ瞬間（この後、シールドが消えるのでShieldEndedも出る）。
    public event Action ShieldBlocked;

    // シールドで防いで、前へ押し出し始めた瞬間（ShieldBlockedと同じタイミング）。
    // 引数は押し出しの初速（m/s）と、押し出す秒数。演出の強さ・長さを押し出しに合わせるのに使う。
    public event Action<float, float> ShieldBlockPushStarted;

    // 自分のブーストを相手に当てて、効果があった瞬間（はじいた／シールドで防がれた／スタンさせた／横ずれだけさせた）。
    // タックル成功はEBoostHitResult.Stunned（BoostHitProfileでスタンOFFのときはPushed）。バックミラーの表示条件・当てたときの演出に使う。
    public event Action<EBoostHitResult> BoostHitLanded;

    // ブーストを当てられてスタンした瞬間・スタンが解けた瞬間（入力を受け付けない間の始まりと終わり）。
    public event Action StunStarted;

    public event Action StunEnded;

    // コースギミックが自分に効果を出した瞬間（CourseGimmickBase.NotifyActivatedから）。演出の窓口（SpeedRingPresentationなど）がギミックの型で絞って受ける。
    public event Action<CourseGimmickBase> GimmickActivated;

    // 妨害弾が当たって、効果を受けた瞬間（シールドで防いだときは出ない。そのときはShieldBlockedが出る）。引数は弾の種類。
    public event Action<JammerTypeProfile> JammerHit;

    // 自分の撃った妨害弾がレーサーに当たった瞬間。引数は弾の種類と、相手が効果を受けたか・防いだか（無敵中などはIgnored）。
    // 命中の演出・UIに使う。
    public event Action<JammerTypeProfile, EJammerHitResult> JammerLanded;

    // 直近のTickでPlayerFlightControllerへ渡したProfile。Initialize前はnull。
    public FlightTuningProfile CurrentProfile { get; private set; }

    public Transform Transform => transform;

    public bool IsBoosting => _boost != null && _boost.IsBoosting;

    public bool IsShielding => _shield != null && _shield.IsActive;

    public bool IsStunned => _stun.IsStunned;

    // ゴールしたか（ゴール後は入力を無視し、妨害弾の発射台のTickも止まる）。
    public bool IsFinished => _isFinished;

    // スタンが解けるまでの残り秒数。スタン中でなければ0。
    public float StunRemainingTime => _stun.StunRemainingTime;

    public Collider BodyCollider => _bodyCollider;

    public Vector3 Velocity => _flightController.Velocity;

    // ブースト中・横ずれ中は、通常の接触を処理しない（ブースト接触の処理を優先する）。
    public bool IgnoresContact => !_isInitialized || IsBoosting || _flightController.IsBeingPushed;

    // 以下は、CPUの入力（判断）・UIなどが読むための値。読むだけで、状態は変えない。

    // コースへの問い合わせ口（中心・左右・上下・トンネル半径）。Initialize前はnull。分岐のあるコースでは、自分のルート（CourseRoute）。
    public ICourseGuide CourseGuide => _flightController.Guide;

    // 分岐のあるコースでの自分のルート（今どの区間を走っているか・本線の距離に直した進行度・CPUが先に分岐を決める窓口）。
    // 分岐の無いコース（RaceManagerのCourse Networkが未設定）ではnull。
    public ICourseRoute CourseRoute => _flightController.Guide as ICourseRoute;

    // 機首の向きの速さ（m/s。最高速度で制限している成分）。
    public float ForwardSpeed => _flightController.ForwardSpeed;

    // 直近のTickで、トンネルの境界（壁）に触れていたか。
    public bool IsTouchingWall => _flightController.IsClampedToTunnel;

    // ブーストのゲージ（0～1）。
    public float BoostGaugeNormalized => _boost.GaugeNormalized;

    // ブーストゲージの自動回復をするか（チュートリアルなど）。止めても、妨害弾を当てたときの回復は効く。
    public bool IsBoostAutoRecoveryEnabled
    {
        get => _boost.IsAutoRecoveryEnabled;
        set => _boost.IsAutoRecoveryEnabled = value;
    }

    // ブーストゲージを指定した値にする（チュートリアルなど）。0～最大量に収める。
    public void SetBoostGauge(float value)
    {
        _boost.SetGauge(value);
    }

    // 今ブーストを発動できるか（ゲージ・待ち時間に加え、シールド中は発動できないことも含める）。
    public bool CanActivateBoost => _boost.CanActivate && !_shield.IsActive && !_effects.IsBoostLocked;

    // ギミック・妨害弾からの時間付きの効果（読むだけ。かけるのはIGimmickRacer.Effectsから）。
    public IRacerEffects Effects => _effects;

    // 今シールドを張れるか（防いだ後の使えない間・ブースト中は張れないことも含める）。
    public bool CanActivateShield => _shield.CanActivate && !_boost.IsBoosting;

    // 防いだ後、シールドが再び使えるようになるまでの残り秒数。使えない間でなければ0。
    public float ShieldBrokenRemainingTime => _shield.BrokenRemainingTime;

    // 今、妨害弾を撃てるか（発射台があり、残弾があって発射間隔が過ぎている。スタン中は撃てない）。標的がいるかは含めない。
    public bool CanFireJammer => _jammerLauncher != null && _jammerLauncher.CanFire && !_stun.IsStunned;

    // 妨害弾の残弾。発射台が無ければ0。
    public int JammerAmmo => _jammerLauncher != null ? _jammerLauncher.Ammo : 0;

    // 演出（GameAudioなど）が、壁に当たった・妨害弾を撃ったイベントを購読するため。発射台は無いこともある。
    public PlayerFlightController FlightController => _flightController;

    public JammerLauncher JammerLauncher => _jammerLauncher;

    // 参加者全員（自分も含む）のRacerData。CPUの入力・妨害弾が周りのレーサーを見るのに使う。RaceManagerがInitializeの前に渡す。
    public IReadOnlyList<IReadOnlyRacerData> Racers { get; private set; } = Array.Empty<IReadOnlyRacerData>();

    // 視界反転の効果がかかっている間、同じ軸の移動の入力を反転するか。Playerは画面を反転する（ViewFlipPresentation）ので反転しない。
    protected virtual bool InvertsMoveOnViewFlip => true;

    // ブーストの消費速度に掛ける補正の倍率。発動するときに1回だけ呼ぶ。1なら補正なし（Playerだけが上書きする）。
    protected virtual float GetBoostConsumptionMultiplier(IReadOnlyRacerData data) => 1f;

    public void SetRacers(IReadOnlyList<IReadOnlyRacerData> racers)
    {
        Racers = racers ?? Array.Empty<IReadOnlyRacerData>();
    }

    // 入力元の初期化（Initializeの中で呼ぶ）。
    protected abstract void InitializeInput();

    // このTickで使う入力。ゴール前のTickごとに1回だけ呼ぶ。nullなら、このTickは飛行の計算をしない。
    protected abstract IRaceInput GetInput(float deltaTime, IReadOnlyRacerData data);

    public void Initialize()
    {
        if (_defaultProfile == null)
        {
            Debug.LogError($"{GetType().Name}: Default Profile が未設定です", this);
            return;
        }

        if (_shield == null || _boostHitProfile == null)
        {
            Debug.LogError($"{GetType().Name}: Shield / Boost Hit Profile が未設定です", this);
            return;
        }

        if (!_boost.Initialize() || !_shield.Initialize())
        {
            return;
        }

        // shild_01が無くても走れるよう、止めずに知らせるだけにする（ブースト接触の当てる・防ぐが効かなくなる）。
        if (_frontShell == null || _backShell == null)
        {
            Debug.LogError($"{GetType().Name}: Front Shell / Back Shell が未設定です（ブーストを当てる・シールドで防ぐ判定が取れません）", this);
        }

        if (_bodyCollider == null)
        {
            _bodyCollider = GetComponent<Collider>();
        }

        if (_boostHitDetector == null)
        {
            _boostHitDetector = GetComponentInChildren<BoostHitDetector>();
        }

        if (_boostHitDetector != null)
        {
            // Initializeが2回呼ばれても二重に購読しないよう、外してから付ける。
            _boostHitDetector.HitLanded -= OnBoostHitLanded;
            _boostHitDetector.HitLanded += OnBoostHitLanded;
        }
        else
        {
            Debug.LogWarning($"{GetType().Name}: BoostHitDetectorが見つからないため、BoostHitLandedは出ません", this);
        }

        _gimmickSensor = CreateGimmickSensor();

        InitializeInput();
        _stun.Reset();
        _effects.Reset();
        _steeringLockTimer = 0f;
        _flightController.Initialize(_defaultProfile);
        _isInitialized = true;
    }

    // 体のColliderがCapsuleColliderでなくても走れるよう、止めずに知らせるだけにする（ギミックを通り抜けるようになる）。
    private RacerGimmickSensor CreateGimmickSensor()
    {
        if (_bodyCollider is not CapsuleCollider body)
        {
            Debug.LogWarning($"{GetType().Name}: 体のColliderがCapsuleColliderではないため、コースギミックの判定を行いません", this);
            return null;
        }

        return new RacerGimmickSensor(body, _flightController, this);
    }

    // 分岐のあるコースで、自分のルートを渡す（RaceManagerがInitializeの後に呼ぶ）。nullなら本線1本（PlayerFlightControllerのCourse Spline）に戻す。
    public void SetCourseRoute(ICourseRoute route)
    {
        _flightController.SetCourseGuide(route);
    }

    // 配置してから、ブースト・シールド・スタン・飛行の内部状態をリセットする（飛行の向きはtransformから取るため、この順番）。
    public void PlaceAt(Vector3 position, Quaternion rotation)
    {
        if (!_isInitialized)
        {
            return;
        }

        transform.SetPositionAndRotation(position, rotation);
        _boost.Initialize();
        _shield.Initialize();
        _stun.Reset();
        _effects.Reset();
        _gimmickSensor?.Reset();
        _steeringLockTimer = 0f;
        _isFinished = false;
        _hasCapturedFinishSpeed = false;
        CurrentProfile = _defaultProfile;
        _flightController.ResetState(CurrentProfile);
        NotifyStateChanges();
    }

    // カウントダウン中はRaceManagerがTickを呼ばないため、ブースト・シールドは使えない。
    // 最後にブースト・シールド・スタンの状態の変化を見て、演出用のイベントを出す（どの経路で始まった・終わったかに関係なく必ず出す）。
    public void Tick(float deltaTime, IReadOnlyRacerData data)
    {
        if (!_isInitialized)
        {
            return;
        }

        TickCore(deltaTime, data);
        NotifyStateChanges();
    }

    private void TickCore(float deltaTime, IReadOnlyRacerData data)
    {
        _data = data;
        _stun.Tick(deltaTime);
        _effects.Tick(deltaTime);
        _steeringLockTimer = Mathf.Max(0f, _steeringLockTimer - deltaTime);
        _isFinished = data.IsFinished;

        // ゴール後は入力を無視し、ブースト・シールドを解除して、通常のProfileでまっすぐ飛ばす。
        // 速度の上限はゴールした瞬間の速度のまま（途中でブーストが切れても変わらないよう、ブーストの最高速度は使わない）。
        // SpeedMultiplierが0になったら（RaceSettingsのGoalStopDuration経過）、その場でぴたっと止め、以降は飛行の計算をしない。
        if (data.IsFinished)
        {
            _boost.ForceStop();
            _shield.ForceStop();
            _boost.Tick(deltaTime, false);
            _shield.Tick(deltaTime, false);

            if (!_hasCapturedFinishSpeed)
            {
                // 最高速度は前進の成分だけにかかるので、基準も前進の速さにする。
                _speedAtFinish = Mathf.Max(0f, _flightController.ForwardSpeed);
                _hasCapturedFinishSpeed = true;

                // ゴール後はギミックの判定をしないので、効果を外し、入っていたギミックにExitを出しておく。
                _effects.Reset();
                _gimmickSensor?.Reset();
            }

            CurrentProfile = _defaultProfile;
            if (data.SpeedMultiplier <= 0f)
            {
                _flightController.Stop();
                return;
            }

            _flightController.Tick(Vector2.zero, _speedAtFinish, _boost.CurrentForwardAcceleration, _boost.CurrentSteeringPower, _boost.CurrentMaxLateralSpeed, CurrentProfile, deltaTime);
            return;
        }

        IRaceInput input = GetInput(deltaTime, data);
        if (input == null)
        {
            return;
        }

        // スタン中は入力を受け付けない（移動・ブースト・シールドのすべて）。
        // シールドで防がれてブーストを解除された後（検証用の切り替えがONのとき）は、移動の入力だけを受け付けない。
        // Moveは入力側で大きさ0～1に制限済み（IRaceInputの約束）なので、ここでは正規化し直さない。
        bool canControl = !_stun.IsStunned;
        Vector2 move = canControl && _steeringLockTimer <= 0f ? input.Move : Vector2.zero;
        if (InvertsMoveOnViewFlip)
        {
            move = ApplyViewFlip(move, _effects.ViewFlip);
        }

        // ブースト禁止の効果がかかったら、発動中でも止める（押し続けていても、禁止の間は再発動しない）。
        if (_effects.IsBoostLocked)
        {
            _boost.ForceStop();
        }

        if (canControl)
        {
            HandleBoostAndShieldInput(input, data);
        }

        _boost.Tick(deltaTime, canControl && input.BoostHeld, !_effects.IsBoostRecoveryStopped);
        _shield.Tick(deltaTime, canControl && input.ShieldHeld);

        // 妨害弾。スタン中は撃てない（再装填は進む）。構えている間にスタンしたら、弾は出ない。
        if (_jammerLauncher != null)
        {
            if (!canControl)
            {
                _jammerLauncher.CancelPendingFire();
            }

            _jammerLauncher.Tick(deltaTime, data, Racers, CourseGuide, canControl && input.JammerPressed);
        }

        CurrentProfile = _defaultProfile;
        float maxSpeed = _boost.CurrentMaxSpeed * _shield.MaxSpeedMultiplier * GetStunSpeedMultiplier() * _effects.MaxSpeedMultiplier;
        float lateralMultiplier = _effects.LateralMultiplier;
        Vector3 positionBeforeFlight = transform.position;
        _flightController.Tick(move, maxSpeed, _boost.CurrentForwardAcceleration, _boost.CurrentSteeringPower * lateralMultiplier, _boost.CurrentMaxLateralSpeed * lateralMultiplier, CurrentProfile, deltaTime);
        _gimmickSensor?.Resolve(transform.position - positionBeforeFlight, deltaTime);
    }

    // ブースト中に他のレーサーと重なったとき、BoostHitDetectorから呼ばれる。
    // ゴール後・無敵中 → 無視、お互いにブースト中 → 少しはじくだけ（ブーストは解除しない）、
    // シールド中 → 後方のshild_01に当たったら防いでシールドが消え、前へ押し出される（加速。初速はBoostHitProfileの設定で、一定かぶつかってきた速さ次第）。体に当たっただけなら無視
    // （シールド中はshild_01同士で判定する）、それ以外 → スタン＋横ずれ（中心どうしが近いほど大きく押し出す。どちらもBoostHitProfileでON/OFFできる）。
    // BoostHitDetector専用の入口なので、IBoostHitReceiverとしてだけ呼べるよう明示的に実装する。
    EBoostHitResult IBoostHitReceiver.ReceiveBoostHit(BoostHitInfo hit)
    {
        if (!_isInitialized || _isFinished || _stun.IsInvincible)
        {
            return EBoostHitResult.Ignored;
        }

        if (_boost.IsBoosting)
        {
            if (!_stun.CanBounce)
            {
                return EBoostHitResult.Ignored;
            }

            _stun.BeginBounceInterval(_boostHitProfile.BounceInterval);
            _flightController.ApplyLateralPush(hit.PushDirection, _boostHitProfile.BounceDistance, _boostHitProfile.PushDuration);
            Log($"ブースト同士で接触（はじく） 距離 {_boostHitProfile.BounceDistance:F1}m");
            return EBoostHitResult.Bounced;
        }

        if (_shield.IsActive)
        {
            if (!hit.HitShell || !_shield.TryBlock())
            {
                return EBoostHitResult.Ignored;
            }

            // 押し出しを始める前の速さで差を取る（ビリヤード方式のとき、ぶつかってきた速さで初速が変わる）。
            float relativeSpeed = hit.AttackerForwardSpeed - _flightController.ForwardSpeed;
            float blockPushSpeed = _boostHitProfile.EvaluateBlockPushSpeed(relativeSpeed);
            float blockPushDuration = _boostHitProfile.BlockPushDuration;
            float blockPushDistance = LateralPush.GetDistanceForInitialSpeed(blockPushSpeed, blockPushDuration);
            _stun.BeginInvincible(_boostHitProfile.InvincibleDuration);
            _flightController.ApplyForwardPush(blockPushDistance, blockPushDuration);
            ShieldBlocked?.Invoke();
            ShieldBlockPushStarted?.Invoke(blockPushSpeed, blockPushDuration);
            Log($"シールドでブースト接触を防いだ 初速 {blockPushSpeed:F1}m/s 前へ {blockPushDistance:F1}m（ぶつかってきた速さ {relativeSpeed:F1}m/s）");
            return EBoostHitResult.Blocked;
        }

        // スタン・横ずれは、BoostHitProfileでそれぞれON/OFFできる（両方OFFなら何も起きない）。
        bool applyStun = _boostHitProfile.ApplyStunOnHit;
        bool applyPush = _boostHitProfile.ApplyPushOnHit;
        if (!applyStun && !applyPush)
        {
            return EBoostHitResult.Ignored;
        }

        if (applyStun)
        {
            _boost.ForceStop();
            _stun.BeginStun(_boostHitProfile.StunDuration, _boostHitProfile.InvincibleDuration);
        }
        else
        {
            // スタンしないときも、重なったまま何度も押し出されないよう無敵にする。
            _stun.BeginInvincible(_boostHitProfile.InvincibleDuration);
        }

        string pushLog = "横ずれなし";
        if (applyPush)
        {
            float pushDistance = _boostHitProfile.EvaluatePushDistance(hit.Closeness);
            _flightController.ApplyLateralPush(hit.PushDirection, pushDistance, _boostHitProfile.PushDuration);
            pushLog = $"横ずれ {pushDistance:F1}m{(hit.HasPushDirection ? "" : "（向き未確定→コース中央側）")}";
        }

        Log($"ブーストを当てられた（{(applyStun ? "スタン" : "スタンなし")}） 近さ {hit.Closeness:F2} {pushLog}");
        return applyStun ? EBoostHitResult.Stunned : EBoostHitResult.Pushed;
    }

    // 自分のブーストが相手に効果を与えたとき（BoostHitDetectorから）。演出・UI向けにそのまま通知する。
    // シールドで防がれたときは、BoostHitProfileの設定がONならブーストを解除する（押し続けていても、しばらく再発動しない）。
    private void OnBoostHitLanded(EBoostHitResult result)
    {
        Log($"ブーストを当てた（{result}）");

        if (result == EBoostHitResult.Blocked && _boostHitProfile.CancelAttackerBoostOnBlock)
        {
            _boost.ForceStop(_boostHitProfile.AttackerBoostLockDuration);
            Log($"シールドで防がれたため、ブーストを解除した（{_boostHitProfile.AttackerBoostLockDuration:F1}秒は再発動しない）");

            if (_boostHitProfile.LockAttackerSteeringOnCancel)
            {
                _steeringLockTimer = Mathf.Max(_steeringLockTimer, _boostHitProfile.AttackerBoostLockDuration);
                Log($"シールドで防がれたため、{_boostHitProfile.AttackerBoostLockDuration:F1}秒は移動の入力を受け付けない");
            }
        }

        BoostHitLanded?.Invoke(result);
    }

    // 通常の接触で食い込んだとき、RacerContactResolverから呼ばれる。
    // RacerContactResolver専用の入口なので、IRacerContactBodyとしてだけ呼べるよう明示的に実装する。
    void IRacerContactBody.ApplyContactCorrection(Vector3 offset, Vector3 blockNormal)
    {
        _flightController.ApplyContactCorrection(offset, blockNormal);
    }

    // 以下は、コースギミック・妨害弾へ渡す窓口（IGimmickRacer）。読む値のうち、上で公開しているもの（IsBoostingなど）はそのまま使う。
    // ギミックからだけ呼ばれる操作なので、IGimmickRacerとしてだけ呼べるよう明示的に実装する。

    IReadOnlyRacerData IGimmickRacer.Data => _data;

    bool IGimmickRacer.IsInvincible => _stun.IsInvincible;

    void IGimmickRacer.ApplyForwardPush(float distance, float duration)
    {
        _flightController.ApplyForwardPush(distance, duration);
    }

    void IGimmickRacer.ApplyLateralPush(Vector3 direction, float distance, float duration)
    {
        _flightController.ApplyLateralPush(direction, distance, duration);
    }

    void IGimmickRacer.ApplyPush(Vector3 direction, float distance, float duration)
    {
        _flightController.ApplyPush(direction, distance, duration);
    }

    void IGimmickRacer.ApplyPlanarPush(Vector3 direction, float distance, float duration)
    {
        _flightController.ApplyPlanarPush(direction, distance, duration);
    }

    void IGimmickRacer.Stun(float duration)
    {
        _boost.ForceStop();
        _stun.BeginStun(duration, _boostHitProfile.InvincibleDuration);
    }

    void IGimmickRacer.StopBoost(float lockDuration)
    {
        _boost.ForceStop(lockDuration);
    }

    void IGimmickRacer.StopFlight(float holdDuration)
    {
        _flightController.Stop();
        _flightController.HoldStill(holdDuration);
    }

    bool IGimmickRacer.TryBlockWithShield()
    {
        if (!_shield.TryBlock())
        {
            return false;
        }

        _stun.BeginInvincible(_boostHitProfile.InvincibleDuration);
        ShieldBlocked?.Invoke();
        return true;
    }

    void IGimmickRacer.NotifyGimmickActivated(CourseGimmickBase gimmick)
    {
        GimmickActivated?.Invoke(gimmick);
    }

    // 妨害弾が当たったとき、JammerProjectileから呼ばれる。
    // ゴール後・無敵中 → 無視、シールド中で防げる種類 → 防いでシールドが消える（種類の設定がONなら、前へ押し出して加速する）、
    // それ以外 → 種類ごとの効果を受ける（防げない種類なら、シールドを張っていても効果を受け、シールドは残る）。
    // JammerProjectile専用の入口なので、IJammerHitReceiverとしてだけ呼べるよう明示的に実装する。
    EJammerHitResult IJammerHitReceiver.ReceiveJammerHit(JammerTypeProfile type)
    {
        if (!_isInitialized || _isFinished || _stun.IsInvincible || type == null)
        {
            return EJammerHitResult.Ignored;
        }

        IGimmickRacer racer = this;
        if (type.CanBeBlockedByShield && _shield.IsActive && racer.TryBlockWithShield())
        {
            if (type.PushOnBlock)
            {
                float pushDistance = LateralPush.GetDistanceForInitialSpeed(type.BlockPushSpeed, type.BlockPushDuration);
                _flightController.ApplyForwardPush(pushDistance, type.BlockPushDuration);
                ShieldBlockPushStarted?.Invoke(type.BlockPushSpeed, type.BlockPushDuration);
            }

            Log($"シールドで妨害弾（{type.DisplayName}）を防いだ{(type.PushOnBlock ? $" 初速 {type.BlockPushSpeed:F1}m/s で加速" : "")}");
            return EJammerHitResult.Blocked;
        }

        type.ApplyToRacer(racer);
        JammerHit?.Invoke(type);
        Log($"妨害弾（{type.DisplayName}）を当てられた");
        return EJammerHitResult.Hit;
    }

    // 自分の撃った妨害弾がレーサーに当たったとき、JammerProjectileから呼ばれる（弾が届く前に自分がゴールしていたら何もしない）。
    void IJammerShooter.NotifyJammerLanded(JammerTypeProfile type, EJammerHitResult result)
    {
        if (!_isInitialized || _isFinished || type == null)
        {
            return;
        }

        Log($"撃った妨害弾（{type.DisplayName}）が当たった 結果 {result}");
        OnJammerLanded(result);
        JammerLanded?.Invoke(type, result);
    }

    // 自分の撃った妨害弾がレーサーに当たったときの処理（Playerだけが上書きする）。
    protected virtual void OnJammerLanded(EJammerHitResult result)
    {
    }

    protected void AddBoostGauge(float amount)
    {
        _boost.AddGauge(amount);
        Log($"ブーストゲージ +{amount:F0} 今 {_boost.Gauge:F1}");
    }

    // 視界反転の向きに合わせて、移動の入力を反転する（CPU用）。
    private static Vector2 ApplyViewFlip(Vector2 move, EViewFlip flip)
    {
        if ((flip & EViewFlip.Horizontal) != 0)
        {
            move.x = -move.x;
        }

        if ((flip & EViewFlip.Vertical) != 0)
        {
            move.y = -move.y;
        }

        return move;
    }

    // ブーストとシールドは同時に使えない。片方を使っている間は、もう片方の「押した」入力を受け付けない（先に押した方を優先）。
    // ブーストは押しっぱなしのままでも、GO・オーバーヒート明け・スタン明け・シールドの解除の後に、ゲージが十分（CanRestartWhileHeld）なら再発動する。
    // シールドは引き続き「押した瞬間」が必要。
    private void HandleBoostAndShieldInput(IRaceInput input, IReadOnlyRacerData data)
    {
        bool wantsBoost = input.BoostPressed || (input.BoostHeld && _boost.CanRestartWhileHeld);
        if (wantsBoost && !_shield.IsActive && !_effects.IsBoostLocked && _boost.CanActivate)
        {
            float consumptionMultiplier = GetBoostConsumptionMultiplier(data);
            if (_boost.TryActivate(data.RankRatio, consumptionMultiplier))
            {
                Log($"ブースト発動 順位の割合 {data.RankRatio:F2} 補正 ×{consumptionMultiplier:F2} 消費 {_boost.ConsumptionPerSecond:F1}/秒 ゲージ {_boost.Gauge:F1}");
            }
        }

        if (input.ShieldPressed && !_boost.IsBoosting && _shield.TryActivate())
        {
            Log("シールド発動");
        }
    }

    // 離した・使い切った・スタン・ゴール・置き直しなど、どの経路で変わっても、前回の通知から変わっていればイベントを出す。
    private void NotifyStateChanges()
    {
        bool isBoosting = IsBoosting;
        if (isBoosting != _wasBoosting)
        {
            _wasBoosting = isBoosting;
            if (isBoosting)
            {
                BoostStarted?.Invoke();
            }
            else
            {
                BoostEnded?.Invoke();
            }
        }

        bool isShielding = IsShielding;
        if (isShielding != _wasShielding)
        {
            _wasShielding = isShielding;
            if (isShielding)
            {
                ShieldStarted?.Invoke();
            }
            else
            {
                ShieldEnded?.Invoke();
            }
        }

        bool isStunned = IsStunned;
        if (isStunned != _wasStunned)
        {
            _wasStunned = isStunned;
            if (isStunned)
            {
                StunStarted?.Invoke();
            }
            else
            {
                StunEnded?.Invoke();
            }
        }

        UpdateShellHitboxes(isBoosting, isShielding);
    }

    // shild_01の当たり判定を、ブースト中は前方・シールド中は後方だけ有効にする。状態の通知と同じく、どの経路で変わっても毎回そろえる。
    private void UpdateShellHitboxes(bool isBoosting, bool isShielding)
    {
        if (_frontShell != null)
        {
            _frontShell.SetActive(isBoosting);
        }

        if (_backShell != null)
        {
            _backShell.SetActive(isShielding);
        }
    }

    private float GetStunSpeedMultiplier()
    {
        return _stun.IsStunned ? _boostHitProfile.StunSpeedMultiplier : 1f;
    }

    protected void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"{GetType().Name}: {message}", this);
        }
    }
}
