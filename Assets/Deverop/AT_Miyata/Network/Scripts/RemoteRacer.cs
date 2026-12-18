using System;
using System.Collections.Generic;
using System.Reflection;
using AT_Murayama.CharacterElectricity;
using AT_Murayama.PlayerAnimation;
using UnityEngine;

// オンライン対戦で、この機械が担当しないレーサーの「代役」（IRacer）。自分では計算せず、NetworkSessionに届いた状態から位置を出すだけ。
// 段階3から、プレイヤーのPCでは相手のプレイヤーとCPU、サーバーでは2人のプレイヤーの代役になる（番号＝NetworkRacerIds）。
// シーンには置かず、オンラインのときだけNetworkRaceBootstrapperが実行時に作る（Create）。
// RaceManagerのCPUの欄に入れて参加させる（NetworkRaceBootstrapperが差し替える）ので、順位・ミニマップなどは今の仕組みのまま相手も対象になる。
// 見た目は、Visual Prefab（CPURacer.prefabなど）を子に作り、計算の部品を外して使う。
// 残すもの：アニメーション、ブーストの炎・shild_01の見た目・スタンの電流（届いた状態で直接動かす）、体のCollider、shild_01の当たり判定。
// ブーストの演出：CPUのブースト中の風（水口さんのCpuBoostTackleEffect。CPUManagerが前提なので見た目からは外れる）と同じものを、
//   相手がブースト中の間だけ出す。相手（このRemoteRacer）にだけ付くので、自分のPlayerには出ない。
//
// 位置（段階2）：届いた状態を遅らせて表示すると、60m/sで6～8m後ろに見えて接触・体当たりが画面と合わないので、
//   最新の状態から速度で「今いるはずの位置」を予測して表示する。Display Delayを0より大きくすると、段階1の「遅らせて補間する」表示に戻る。
//   ・時間軸：送った側のPCの時計（SenderTime）を、2台の時計のずれ（届いた時刻との差の一番小さい値）で自分の時計に直す。
//     届くたびの通信の遅れの揺れは入らない（一番小さい値は、たまたま速く届いたときの値なので安定する）。
//   ・速度：届いた位置の差から出す（押し出し・壁・接触の補正も入った実際の動き。相手の時間がヒットストップで止まれば0になる）。
//   ・新しい状態が届いて予測が変わったら、「届く前の予測」と「届いた後の予測」を同じ時刻で比べ、その差だけをなめらかに寄せる。
//     （2026-12-07：前は「前のフレームの表示位置」と比べていたため、1フレーム分の移動（60m/sで約1m）を外れとみなし、
//       届くたびに後ろへ引き戻されてカクついていた）
//   ・向き：届く間隔（1秒30回）で段々に回らないよう、届いた向きへ少しずつ回す。
//
// 相手との接触（段階2）：既存のレーサーと同じ受け口を持つ「代役」になり、既存のコードからは普通のレーサーに見えるようにする。
// ・通常の接触（IRacerContactBody）：RacerContactResolverが自分のPlayerとの食い込みを押し戻す。直すのは自分のPlayerの分だけ
//   （相手の分は相手のPCが直す）なので、ApplyContactCorrectionでは何もしない。
// ・ブーストの体当たり（IBoostHitReceiver）：当てた側（自分）のPCで決める。自分のBoostHitDetectorから呼ばれたら、相手の状態から結果を予測して
//   その場で返し（自分の側の演出・ブーストの解除は今のコードのまま動く）、相手のPCへ送る。効果は相手のPCが相手のPlayerにかける。
//   重なっている間に何度も送らないよう、無敵・はじいた後の間隔は自分でもまねる（BoostHitProfile）。
//   相手のBoostHitDetector（見た目の中）は横幅を読むためだけに残し、IBoostAttackerとしては常にブーストしていないことにする
//   （相手のブーストが自分に当たったかは、相手のPCが決めるため）。
// ・妨害弾（IJammerHitReceiver / IJammerShooter）：当てられた側のPCで決める。
//   自分の撃った弾が自分のPCで相手に当たっても、効果は出さずIgnoredを返す（見た目だけ。相手のPCに作られた同じ弾で決まる）。
//   相手の撃った弾（NetworkRemoteJammerが自分のPCに作る）が自分のPlayerに当たったら、弾は撃った人（この相手）へ結果を知らせてくるので、
//   それをJammerLandedReportedで出す（NetworkRemoteJammerが相手のPCへ送る）。
public class RemoteRacer : MonoBehaviour, IRacer, IRacerContactBody, IBoostHitReceiver, IBoostAttacker, IJammerHitReceiver, IJammerShooter, ICpuHumanRacer
{
    [Tooltip("見た目に使うレーサーのPrefab（CPURacer.prefabなど）。計算の部品は起動時に外す。未設定なら見た目なし（接触・体当たりの判定もなし）")]
    [SerializeField] private GameObject _visualPrefab;

    [Header("位置")]
    [Tooltip("0：最新の状態から今の位置を予測して表示する（接触・体当たりが画面と合う）。0より大きい：届いた状態をこの秒数だけ遅らせて補間する（段階1の方式。なめらかだが、相手が後ろに見える）")]
    [SerializeField] private float _displayDelay = 0f;

    [Tooltip("最新の状態から先へ予測する最大の秒数（状態が途切れたとき、これより先へは動かさない）")]
    [SerializeField] private float _maxPredictionTime = 0.25f;

    [Tooltip("予測が外れた分を寄せる速さ（秒。この秒数で約63%寄せる）。0ならすぐ合わせる")]
    [SerializeField] private float _correctionSmoothTime = 0.1f;

    [Tooltip("予測の外れがこの距離（m）より大きければ、寄せずにすぐ合わせる（置き直したときなど）")]
    [SerializeField] private float _snapDistance = 10f;

    [Tooltip("向きを、届いた向きへ寄せる速さ（秒。この秒数で約63%回す）。0なら届いた向きをそのまま使う")]
    [SerializeField] private float _rotationSmoothTime = 0.05f;

    [Tooltip("2台の時計のずれの見積もりを、1秒あたりこの秒数まで大きくしてよい（通信の遅れが増えたときに追いつくため）。小さいほど揺れに強い")]
    [SerializeField] private float _clockOffsetRiseRate = 0.01f;

    [Header("ブーストの演出")]
    [Tooltip("相手がブースト中に出す演出（TackleEffect.prefab）。未設定なら、Visual PrefabのCpuBoostTackleEffectと同じものを使う")]
    [SerializeField] private TackleEffect _boostEffectPrefab;

    [Tooltip("演出を出す位置（相手から見たローカル座標）。Boost Effect Prefabが未設定なら、CpuBoostTackleEffectと同じ値を使う")]
    [SerializeField] private Vector3 _boostEffectOffset = new Vector3(0f, 1f, 2f);

    [Header("デバッグ")]
    [SerializeField] private bool _showDebugLogs = true;

    // ネットワークの番号（NetworkRacerIds。プレイヤーはSlot、CPUは2から）。
    private int _racerId = NetworkRacerIds.None;
    private NetworkRacerSnapshot _current;
    private bool _hasReceived;
    private IReadOnlyRacerData _data;

    // 予測の外れをなめらかに寄せるための、表示の位置と予測の位置の差。
    private Vector3 _correctionOffset;
    private bool _hasDisplayed;

    // 予測のもとにしている状態（最新の状態と、位置の差から出した速度）。
    private bool _hasModel;
    private Vector3 _modelPosition;
    private Vector3 _modelVelocity;
    private double _modelSenderTime;

    // 処理済みの一番新しい状態の、送った側の時刻。
    private double _lastProcessedSenderTime = double.NegativeInfinity;

    // 2台の時計のずれ：自分の時計 ＝ 送った側の時計 ＋ これ（通信の遅れも含む）。まだ分からなければNaN。
    private double _clockOffset = double.NaN;
    private double _clockOffsetUpdatedAt;

    // ブーストの体当たり：当てられた側の判定をまねるための、自分のPCでの時刻（Time.time）。
    private BoostHitProfile _boostHitProfile;
    private float _invincibleUntil;
    private float _bounceUntil;
    private bool _wasStunned;

    // 見た目の部品（無ければnull・空）。
    private Collider _bodyCollider;
    private ShieldShellHitbox _backShellHitbox;
    private ShieldShellView _frontShellView;
    private ShieldShellView _backShellView;
    private BoostFlameView[] _flameViews = new BoostFlameView[0];
    private CharacterElectricityPreview[] _electricities = new CharacterElectricityPreview[0];
    private TackleEffect _boostEffect;
    private RacerAnimationController _animation;
    private bool _hasRaceStarted;

    // 見た目に出している状態（変わったときだけ動かす）。
    private bool _shownBoosting;
    private bool _shownShielding;
    private bool _shownStunned;

    // 相手の撃った妨害弾が、自分のPCで自分のPlayerに当たったとき（NetworkRemoteJammerが相手のPCへ送る）。
    public event Action<JammerTypeProfile, EJammerHitResult> JammerLandedReported;

    public Transform Transform => transform;

    public bool IsBoosting => _current.IsBoosting;

    public bool IsShielding => _current.IsShielding;

    public bool IsStunned => _current.IsStunned;

    public int RacerId => _racerId;

    // プレイヤー（人）の代役か（CPUの追い上げ補正が、先頭のプレイヤーとの差を見るのに使う）。
    public bool IsHumanRacer => NetworkRacerIds.IsPlayer(_racerId);

    // 直近のTickでRaceManagerから受け取った、相手の情報（妨害弾の撃ち主として使う）。
    public IReadOnlyRacerData Data => _data;

    // 予測した今の速度（m/s）。
    public Vector3 Velocity => _current.Velocity;

    public Collider BodyCollider => _bodyCollider;

    // 状態が届くまで・ブースト中は、通常の接触を処理しない（自分のPlayerと同じ決まり）。
    public bool IgnoresContact => !_hasReceived || _current.IsBoosting;

    // 実行時に作る（NetworkRaceBootstrapperが、オンラインのときだけ）。見た目はAwakeで作るので、止めた状態で設定してから動かす。
    // visualSourceはPrefabでも、シーンのCPU（止めたもの）でもよい（複製して計算の部品を外す）。
    public static RemoteRacer Create(GameObject visualSource, int racerId, string displayName)
    {
        var gameObject = new GameObject(displayName);
        gameObject.SetActive(false);
        RemoteRacer racer = gameObject.AddComponent<RemoteRacer>();
        racer._visualPrefab = visualSource;
        racer._racerId = racerId;
        gameObject.SetActive(true);
        return racer;
    }

    // 別のレーサーの代役に付け替える（相手が来なかったとき、相手の枠を走るCPUの代役にする。NetworkRaceBootstrapperが呼ぶ）。
    // 今の位置から、新しい番号の状態が届くのを待つ。
    public void ChangeRacerId(int racerId, string displayName)
    {
        _racerId = racerId;
        name = displayName;
        _hasReceived = false;
        PlaceAt(transform.position, transform.rotation);
    }

    // 体当たりの結果の予測に使う。自分のPlayerと同じアセット（NetworkRaceBootstrapperが渡す）。
    public void SetBoostHitProfile(BoostHitProfile profile)
    {
        _boostHitProfile = profile;
    }

    public void PlaceAt(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        _current = new NetworkRacerSnapshot { Position = position, Rotation = rotation };
        _correctionOffset = Vector3.zero;
        _hasDisplayed = false;
        _hasModel = false;
        _invincibleUntil = 0f;
        _bounceUntil = 0f;
    }

    // 位置はUpdateで毎フレーム合わせるので、Tickでは情報を受け取るだけ（カウントダウン中・ポーズ中も相手の位置は届いたとおりに出す）。
    public void Tick(float deltaTime, IReadOnlyRacerData data)
    {
        _data = data;
    }

    // 相手が妨害弾を撃ち始めた（相手のPCから届いた）。体の攻撃モーションを再生する。
    public void PlayJammerFire()
    {
        if (_animation != null)
        {
            _animation.TriggerFire();
        }
    }

    // 相手がシールドで防いだ（相手のPCから届いた）。
    public void PlayShieldBlocked()
    {
        if (_backShellView != null)
        {
            _backShellView.Shatter();
        }
    }

    private void Awake()
    {
        CreateVisual();
    }

    private void Start()
    {
        // CharacterElectricityPreviewは、初期値でスタン中（放電あり）になっているため、始めに止めておく（StunPresentationと同じ）。
        foreach (CharacterElectricityPreview electricity in _electricities)
        {
            if (electricity != null)
            {
                electricity.SetStun(false, immediate: true);
            }
        }

        ApplyPresentation(force: true);
    }

    private void Update()
    {
        UpdateAnimation();

        NetworkSession session = NetworkSession.Current;
        if (session == null || !NetworkRacerIds.IsValid(_racerId))
        {
            return;
        }

        IReadOnlyList<NetworkRacerSnapshot> snapshots = session.GetSnapshots(_racerId);
        if (snapshots.Count == 0)
        {
            return;
        }

        if (!_hasReceived)
        {
            _hasReceived = true;
            Log("相手の状態が届き始めました");
        }

        double now = Time.unscaledTimeAsDouble;
        bool hadModel = _hasModel;
        Vector3 positionBefore = hadModel ? PredictPosition(now) : Vector3.zero;
        bool isChanged = ProcessNewSnapshots(snapshots);

        NetworkRacerSnapshot latest = snapshots[snapshots.Count - 1];
        Vector3 position;
        Quaternion rotation;
        if (_displayDelay > 0f)
        {
            NetworkRacerSnapshot sampled = Sample(snapshots, now - _clockOffset - _displayDelay);
            position = sampled.Position;
            rotation = sampled.Rotation;
            _correctionOffset = Vector3.zero;
        }
        else
        {
            position = PredictPosition(now);
            rotation = latest.Rotation;
            UpdateCorrection(isChanged && hadModel, positionBefore - position);
            position += _correctionOffset;
        }

        if (_hasDisplayed && _rotationSmoothTime > 0f)
        {
            rotation = Quaternion.Slerp(transform.rotation, rotation, 1f - Mathf.Exp(-Time.unscaledDeltaTime / _rotationSmoothTime));
        }

        _current = latest;
        _current.Velocity = _modelVelocity;
        transform.SetPositionAndRotation(position, rotation);
        _hasDisplayed = true;

        UpdateStunMirror();
        ApplyPresentation(force: false);
    }

    // まだ処理していない状態を読み、時計のずれと、予測のもと（最新の位置・速度）を更新する。新しい状態があればtrue。
    private bool ProcessNewSnapshots(IReadOnlyList<NetworkRacerSnapshot> snapshots)
    {
        int count = snapshots.Count;
        NetworkRacerSnapshot latest = snapshots[count - 1];
        if (latest.SenderTime <= _lastProcessedSenderTime && _hasModel)
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            if (snapshots[i].SenderTime > _lastProcessedSenderTime)
            {
                UpdateClockOffset(snapshots[i]);
            }
        }

        _lastProcessedSenderTime = latest.SenderTime;
        _modelPosition = latest.Position;
        _modelSenderTime = latest.SenderTime;
        _modelVelocity = EstimateVelocity(snapshots);
        _hasModel = true;
        return true;
    }

    // 届いた時刻との差の一番小さい値を、時計のずれとする。大きくなる方へは、少しずつしか動かさない（揺れを入れないため）。
    private void UpdateClockOffset(NetworkRacerSnapshot snapshot)
    {
        double sample = snapshot.ReceivedTime - snapshot.SenderTime;
        if (double.IsNaN(_clockOffset))
        {
            _clockOffset = sample;
        }
        else
        {
            double elapsed = Math.Max(0d, snapshot.ReceivedTime - _clockOffsetUpdatedAt);
            _clockOffset = Math.Min(sample, _clockOffset + elapsed * _clockOffsetRiseRate);
        }

        _clockOffsetUpdatedAt = snapshot.ReceivedTime;
    }

    // 最新の2つの位置の差から速度を出す。間隔がおかしい（状態が1つだけ・途切れていた）ときは、送られてきた速度を使う。
    private static Vector3 EstimateVelocity(IReadOnlyList<NetworkRacerSnapshot> snapshots)
    {
        int count = snapshots.Count;
        NetworkRacerSnapshot latest = snapshots[count - 1];
        if (count < 2)
        {
            return latest.Velocity;
        }

        NetworkRacerSnapshot previous = snapshots[count - 2];
        double interval = latest.SenderTime - previous.SenderTime;
        if (interval < 0.005d || interval > 0.25d)
        {
            return latest.Velocity;
        }

        return (latest.Position - previous.Position) / (float)interval;
    }

    // 予測のもとから、今（自分の時計）まで先へ動かした位置（最大 Max Prediction Time）。
    private Vector3 PredictPosition(double now)
    {
        double ahead = Math.Min(Math.Max(0d, now - _clockOffset - _modelSenderTime), _maxPredictionTime);
        return _modelPosition + _modelVelocity * (float)ahead;
    }

    // jump：新しい状態で予測が跳んだ量（届く前の予測 − 届いた後の予測。同じ時刻で比べる）。その分を表示に残し、少しずつ0へ寄せる。
    private void UpdateCorrection(bool isChanged, Vector3 jump)
    {
        if (isChanged && _hasDisplayed)
        {
            _correctionOffset += jump;
            if (_correctionOffset.sqrMagnitude > _snapDistance * _snapDistance)
            {
                _correctionOffset = Vector3.zero;
            }
        }

        _correctionOffset = _correctionSmoothTime > 0f
            ? _correctionOffset * Mathf.Exp(-Time.unscaledDeltaTime / _correctionSmoothTime)
            : Vector3.zero;
    }

    // renderTime（送った側の時計）の前後の2つの間を補間する。最新より先なら、送られてきた速度で少しだけ先へ動かす。
    private NetworkRacerSnapshot Sample(IReadOnlyList<NetworkRacerSnapshot> snapshots, double renderTime)
    {
        int count = snapshots.Count;
        if (renderTime <= snapshots[0].SenderTime)
        {
            return snapshots[0];
        }

        for (int i = count - 1; i > 0; i--)
        {
            NetworkRacerSnapshot older = snapshots[i - 1];
            NetworkRacerSnapshot newer = snapshots[i];
            if (renderTime < older.SenderTime)
            {
                continue;
            }

            if (renderTime <= newer.SenderTime)
            {
                float t = (float)((renderTime - older.SenderTime) / (newer.SenderTime - older.SenderTime));
                return Lerp(older, newer, t);
            }

            break;
        }

        // 最新より先：途切れている間だけ先へ動かす。
        NetworkRacerSnapshot latest = snapshots[count - 1];
        double ahead = Math.Min(renderTime - latest.SenderTime, _maxPredictionTime);
        latest.Position += latest.Velocity * (float)ahead;
        return latest;
    }

    // ボタンの状態は新しい方を使う。
    private static NetworkRacerSnapshot Lerp(NetworkRacerSnapshot a, NetworkRacerSnapshot b, float t)
    {
        NetworkRacerSnapshot result = b;
        result.Position = Vector3.Lerp(a.Position, b.Position, t);
        result.Rotation = Quaternion.Slerp(a.Rotation, b.Rotation, t);
        result.Velocity = Vector3.Lerp(a.Velocity, b.Velocity, t);
        return result;
    }

    // ===== 通常の接触 =====

    // 相手の位置は届いた状態で決まるので、ここでは動かさない（相手の分は相手のPCが直す）。
    void IRacerContactBody.ApplyContactCorrection(Vector3 offset, Vector3 blockNormal)
    {
    }

    // ===== ブーストの体当たり =====

    // 相手のBoostHitDetectorは横幅を読むためだけに残しているので、相手は自分のPCでは誰にも当てない。
    Transform IBoostAttacker.Transform => transform;

    bool IBoostAttacker.IsBoosting => false;

    float IBoostAttacker.ForwardSpeed => 0f;

    // 自分のBoostHitDetectorから呼ばれる（重なっている間は毎フレーム）。
    // 相手のRacerManagerBase.ReceiveBoostHitと同じ順に判断して結果を予測し、効果がありそうなら相手のPCへ送る。
    EBoostHitResult IBoostHitReceiver.ReceiveBoostHit(BoostHitInfo hit)
    {
        EBoostHitResult predicted = PredictBoostHit(hit);
        if (predicted == EBoostHitResult.Ignored)
        {
            return predicted;
        }

        NetworkSession session = NetworkSession.Current;
        if (session != null)
        {
            session.SendBoostHit(new NetworkBoostHit
            {
                // 当てたのは、プレイヤーのPCなら自分のPlayer。サーバー（CPU）では分からないので None（受け取る側はログにしか使わない）。
                AttackerId = session.LocalSlot >= 0 ? session.LocalSlot : NetworkRacerIds.None,
                TargetId = _racerId,
                PushDirection = hit.PushDirection,
                Closeness = hit.Closeness,
                HitShell = hit.HitShell,
                AttackerForwardSpeed = hit.AttackerForwardSpeed,
                PredictedResult = predicted,
            });
        }

        Log($"ブーストを当てた → 担当の機械へ送りました（予測：{predicted}、近さ {hit.Closeness:F2}、shild_01 {hit.HitShell}）");
        return predicted;
    }

    private EBoostHitResult PredictBoostHit(BoostHitInfo hit)
    {
        if (!_hasReceived || _boostHitProfile == null || (_data != null && _data.IsFinished))
        {
            return EBoostHitResult.Ignored;
        }

        float now = Time.time;
        if (_current.IsStunned || now < _invincibleUntil)
        {
            return EBoostHitResult.Ignored;
        }

        if (_current.IsBoosting)
        {
            if (now < _bounceUntil)
            {
                return EBoostHitResult.Ignored;
            }

            _bounceUntil = now + _boostHitProfile.BounceInterval;
            return EBoostHitResult.Bounced;
        }

        if (_current.IsShielding)
        {
            if (!hit.HitShell)
            {
                return EBoostHitResult.Ignored;
            }

            _invincibleUntil = now + _boostHitProfile.InvincibleDuration;
            return EBoostHitResult.Blocked;
        }

        bool applyStun = _boostHitProfile.ApplyStunOnHit;
        if (!applyStun && !_boostHitProfile.ApplyPushOnHit)
        {
            return EBoostHitResult.Ignored;
        }

        // スタンするなら、スタンが届くまでの間とスタン中の分も無敵にしておく（スタンが解けた後の無敵はUpdateStunMirrorで足す）。
        _invincibleUntil = now + (applyStun ? _boostHitProfile.StunDuration : 0f) + _boostHitProfile.InvincibleDuration;
        return applyStun ? EBoostHitResult.Stunned : EBoostHitResult.Pushed;
    }

    // スタンが解けた後の無敵（理由がギミック・妨害弾でも同じ）をまねる。
    private void UpdateStunMirror()
    {
        if (_wasStunned && !_current.IsStunned && _boostHitProfile != null)
        {
            _invincibleUntil = Mathf.Max(_invincibleUntil, Time.time + _boostHitProfile.InvincibleDuration);
        }

        _wasStunned = _current.IsStunned;
    }

    // ===== 妨害弾 =====

    // 自分の撃った弾が自分のPCで相手に当たった：見た目だけなので効果は出さない（相手のPCに作られた同じ弾で決まる）。
    EJammerHitResult IJammerHitReceiver.ReceiveJammerHit(JammerTypeProfile type)
    {
        return EJammerHitResult.Ignored;
    }

    // 相手の撃った弾（自分のPCに作った同じ弾）が、自分のPlayerに当たった。
    void IJammerShooter.NotifyJammerLanded(JammerTypeProfile type, EJammerHitResult result)
    {
        JammerLandedReported?.Invoke(type, result);
    }

    // ===== 演出 =====

    // 届いたブースト・シールド・スタンの状態が変わったら、見た目の部品を直接動かす（BoostPresentation・ShieldPresentation・StunPresentationの代わり）。
    private void ApplyPresentation(bool force)
    {
        bool isBoosting = _current.IsBoosting;
        bool isShielding = _current.IsShielding;
        bool isStunned = _current.IsStunned;

        if (force || isBoosting != _shownBoosting)
        {
            _shownBoosting = isBoosting;
            SetShellVisible(_frontShellView, isBoosting);
            SetBoostEffectVisible(isBoosting);
            foreach (BoostFlameView flame in _flameViews)
            {
                if (flame != null)
                {
                    flame.SetBoosting(isBoosting);
                }
            }
        }

        if (force || isShielding != _shownShielding)
        {
            _shownShielding = isShielding;
            SetShellVisible(_backShellView, isShielding);
            if (_backShellHitbox != null)
            {
                _backShellHitbox.SetActive(isShielding);
            }
        }

        if (force || isStunned != _shownStunned)
        {
            _shownStunned = isStunned;
            foreach (BoostFlameView flame in _flameViews)
            {
                if (flame != null)
                {
                    flame.SetStunned(isStunned);
                }
            }

            if (!force)
            {
                foreach (CharacterElectricityPreview electricity in _electricities)
                {
                    if (electricity != null)
                    {
                        electricity.SetStun(isStunned);
                    }
                }
            }
        }
    }

    // 体のモーション。RacerAnimationControllerは状態をRacerManagerBaseから読むが、代役では外してあるので、届いた状態を代わりに渡す。
    // 一度レースが始まったら、ポーズから再開するカウントダウンではスタート前の姿勢に戻さない（RacerAnimationControllerと同じ）。
    private void UpdateAnimation()
    {
        if (_animation == null)
        {
            return;
        }

        RaceManager raceManager = _animation.RaceManager;
        if (raceManager != null && (raceManager.State == ERaceState.Racing || raceManager.State == ERaceState.Finished))
        {
            _hasRaceStarted = true;
        }

        _animation.ManualIsRacing = _hasRaceStarted;
        _animation.ManualIsBoosting = _current.IsBoosting;
        _animation.ManualIsShielding = _current.IsShielding;
        _animation.ManualIsStunned = _current.IsStunned;
    }

    // CpuBoostTackleEffectと同じく、初めてブーストしたときに作り、あとは表示を切り替える。
    private void SetBoostEffectVisible(bool isVisible)
    {
        if (isVisible && _boostEffect == null && _boostEffectPrefab != null)
        {
            _boostEffect = Instantiate(_boostEffectPrefab, transform, false);
            _boostEffect.transform.localPosition = _boostEffectOffset;
        }

        if (_boostEffect != null && _boostEffect.gameObject.activeSelf != isVisible)
        {
            _boostEffect.gameObject.SetActive(isVisible);
        }
    }

    private static void SetShellVisible(ShieldShellView view, bool isVisible)
    {
        if (view == null)
        {
            return;
        }

        if (isVisible)
        {
            view.Show();
        }
        else
        {
            view.Hide();
        }
    }

    // ===== 見た目 =====

    // 子に見た目を作る。止めた親の下に作るとAwakeが呼ばれないので、その間に計算の部品を外してから動かす。
    private void CreateVisual()
    {
        if (_visualPrefab == null)
        {
            return;
        }

        var holder = new GameObject("VisualHolder");
        holder.SetActive(false);
        holder.transform.SetParent(transform, false);

        GameObject visual = Instantiate(_visualPrefab, holder.transform, false);
        visual.name = "Visual";

        // シーンのCPUを写したときは、シーンでの位置が付いてくるので、自分の位置に合わせる。
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        CopyBoostEffectSettings(visual);
        StripVisual(visual);
        FindVisualParts(visual);

        visual.transform.SetParent(transform, false);

        // 止めてあるシーンのCPUを写したときは、写したものも止まっているので動かす（計算の部品は外した後）。
        visual.SetActive(true);
        Destroy(holder);
    }

    // Boost Effect Prefabが未設定なら、見た目のCpuBoostTackleEffectの設定（外す前）を写す。
    // 他の人のスクリプトを変えずに読むため、Inspectorの項目（_effectPrefab・_localOffset）をリフレクションで読む。
    private void CopyBoostEffectSettings(GameObject visual)
    {
        if (_boostEffectPrefab != null)
        {
            return;
        }

        CpuBoostTackleEffect source = visual.GetComponentInChildren<CpuBoostTackleEffect>(true);
        if (source == null)
        {
            return;
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        FieldInfo prefabField = typeof(CpuBoostTackleEffect).GetField("_effectPrefab", flags);
        FieldInfo offsetField = typeof(CpuBoostTackleEffect).GetField("_localOffset", flags);
        if (prefabField == null || offsetField == null)
        {
            Debug.LogWarning("RemoteRacer: CpuBoostTackleEffect の設定が読めません（項目の名前が変わったかもしれません）。Boost Effect Prefab を設定してください", this);
            return;
        }

        _boostEffectPrefab = prefabField.GetValue(source) as TackleEffect;
        _boostEffectOffset = (Vector3)offsetField.GetValue(source);
    }

    private void FindVisualParts(GameObject visual)
    {
        _bodyCollider = FindBodyCollider(visual);
        if (_bodyCollider == null)
        {
            Debug.LogWarning("RemoteRacer: 見た目に体のColliderが見つからないため、相手との接触・体当たりの判定はしません", this);
        }

        foreach (ShieldShellHitbox hitbox in visual.GetComponentsInChildren<ShieldShellHitbox>(true))
        {
            if (IsUnder(hitbox.transform, visual.transform, "Back"))
            {
                _backShellHitbox = hitbox;
            }
        }

        foreach (ShieldShellView view in visual.GetComponentsInChildren<ShieldShellView>(true))
        {
            if (IsUnder(view.transform, visual.transform, "Front"))
            {
                _frontShellView = view;
            }
            else if (IsUnder(view.transform, visual.transform, "Back"))
            {
                _backShellView = view;
            }
        }

        _flameViews = visual.GetComponentsInChildren<BoostFlameView>(true);
        _electricities = visual.GetComponentsInChildren<CharacterElectricityPreview>(true);

        // 状態はUpdateAnimationで渡す（RacerAnimationControllerが起動する前に切り替えておく）。
        _animation = visual.GetComponentInChildren<RacerAnimationController>(true);
        if (_animation != null)
        {
            _animation.UseManualTestOverride = true;
        }
    }

    // 体のCollider：見た目の一番上のCollider（RacerManagerBaseと同じ）。無ければ、shild_01以外で最初のTriggerでないCollider。
    private static Collider FindBodyCollider(GameObject visual)
    {
        if (visual.TryGetComponent(out Collider rootCollider))
        {
            return rootCollider;
        }

        foreach (Collider candidate in visual.GetComponentsInChildren<Collider>(true))
        {
            if (!candidate.isTrigger && candidate.GetComponentInParent<ShieldShellHitbox>() == null)
            {
                return candidate;
            }
        }

        return null;
    }

    // childからrootまでの間に、名前がprefixで始まるオブジェクトがあるか（FrontShell・BackShellの区別に使う）。
    private static bool IsUnder(Transform child, Transform root, string prefix)
    {
        for (Transform current = child; current != null && current != root; current = current.parent)
        {
            if (current.name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // 残す部品以外のスクリプトを外し、体とshild_01の当たり判定以外のColliderを止める。カメラ・AudioListenerがあれば止める。
    // RequireComponentで他から必要とされている部品は消せないので、必要とする側が消えるまでくり返す。
    private static void StripVisual(GameObject visual)
    {
        foreach (Camera camera in visual.GetComponentsInChildren<Camera>(true))
        {
            camera.enabled = false;
        }

        foreach (AudioListener listener in visual.GetComponentsInChildren<AudioListener>(true))
        {
            listener.enabled = false;
        }

        Collider body = FindBodyCollider(visual);
        foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
        {
            // shild_01の当たり判定は、ShieldShellHitboxが起動時に止め、表示に合わせて切り替える。
            if (collider != body && collider.GetComponent<ShieldShellHitbox>() == null)
            {
                collider.enabled = false;
            }
        }

        // 自分のPlayerのTriggerの判定を受けるため、Rigidbodyは当たりを残したままKinematicにする。
        foreach (Rigidbody body3D in visual.GetComponentsInChildren<Rigidbody>(true))
        {
            body3D.isKinematic = true;
        }

        var all = new List<MonoBehaviour>();
        var remaining = new List<MonoBehaviour>();
        foreach (MonoBehaviour behaviour in visual.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null)
            {
                continue;
            }

            all.Add(behaviour);
            if (!IsKeptBehaviour(behaviour))
            {
                remaining.Add(behaviour);
            }
        }

        for (int pass = 0; pass < 8 && remaining.Count > 0; pass++)
        {
            for (int i = remaining.Count - 1; i >= 0; i--)
            {
                MonoBehaviour behaviour = remaining[i];
                if (behaviour == null)
                {
                    remaining.RemoveAt(i);
                    continue;
                }

                if (IsRequiredByOthers(behaviour, all))
                {
                    continue;
                }

                all.Remove(behaviour);
                DestroyImmediate(behaviour);
                remaining.RemoveAt(i);
            }
        }

        if (remaining.Count > 0)
        {
            Debug.LogWarning($"RemoteRacer: 見た目から外せなかった部品があります（{remaining.Count}個）。先頭：{remaining[0].GetType().Name}", remaining[0]);
        }
    }

    // 見た目に残す部品：アニメーション、演出の見た目（炎・shild_01・電流）、shild_01の当たり判定、BoostHitDetector（横幅を読むため）。
    private static bool IsKeptBehaviour(MonoBehaviour behaviour)
    {
        if (behaviour is RacerAnimationController
            || behaviour is BoostFlameView
            || behaviour is BoostFlameStunModifier
            || behaviour is ShieldShellView
            || behaviour is ShieldShellHitbox
            || behaviour is BoostHitDetector)
        {
            return true;
        }

        // 村山さんの電流の部品（CharacterElectricityPreviewと、そこから使う粒子の部品）。
        return behaviour.GetType().Namespace == typeof(CharacterElectricityPreview).Namespace;
    }

    private static bool IsRequiredByOthers(MonoBehaviour target, List<MonoBehaviour> others)
    {
        Type targetType = target.GetType();
        foreach (MonoBehaviour other in others)
        {
            if (other == null || other == target || other.gameObject != target.gameObject)
            {
                continue;
            }

            object[] attributes = other.GetType().GetCustomAttributes(typeof(RequireComponent), true);
            foreach (RequireComponent require in attributes)
            {
                if (IsAssignable(require.m_Type0, targetType) || IsAssignable(require.m_Type1, targetType) || IsAssignable(require.m_Type2, targetType))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsAssignable(Type required, Type actual)
    {
        return required != null && required.IsAssignableFrom(actual);
    }

    private void OnDestroy()
    {
        if (_boostEffect != null)
        {
            Destroy(_boostEffect.gameObject);
        }
    }

    private void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"RemoteRacer({name}): {message}", this);
        }
    }
}
