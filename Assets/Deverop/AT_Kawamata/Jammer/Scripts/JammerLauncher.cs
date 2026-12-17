using System.Collections.Generic;
using UnityEngine;

// 妨害弾の発射台。レーサー（Player／CPU）のプレハブに付け、RacerManagerBaseのJammer Launcherに入れる（ゴール前のTickごとにTickが呼ばれる）。
// 残弾・発射間隔・再装填を管理し、入力の「撃つ」（IRaceInput.JammerPressed。キーボードはQ）で、今の種類（Typesのうち選んでいるもの）の弾を標的へ撃つ。
// ・レーサーを狙う種類：自分より順位が高いレーサーのうち、コース上の距離が一番近いレーサー（ゴール済みは除く）
// ・リングを狙う種類：シーンの加速リング（JammerTargetRegistry）のうち、自分より前にある一番近い、まだ減速リングになっていないもの
// 撃つ操作で残弾を減らして構えに入り（発射のアニメーションは残弾の減りを見て始まる）、JammerProfileのFireDelay後に弾を出す。Fire Delay Overrideが0より大きければ、代わりにその秒数を使う（Player用）。
// Warning Duration（予告）があるときは、操作してすぐは残弾を減らさず、弾が出るFireDelay前になってから減らして構えに入る。
// 標的がいなければ撃たない（弾は減らない）。構えている間に標的がいなくなった・スタンした場合は、弾を出さずに残弾を戻す。弾は1発ずつ回復する（最大数より少ない間だけタイマーが進み、撃ってもリセットしない）。
// 弾を出す位置は、JammerProfileのSpawn Offset。Muzzleが入っている間（Playerの1人称の腕。FirstPersonArmsPresentation）は、その位置から出す。
// 種類の切り替えは、Inspectorのボタン（JammerLauncherEditor）かSelectTypeで行う。
public class JammerLauncher : MonoBehaviour
{
    [SerializeField] private JammerProfile _profile;

    [Tooltip("切り替えられる弾の種類。Inspectorのボタンで選ぶ")]
    [SerializeField] private List<JammerTypeProfile> _types = new List<JammerTypeProfile>();

    [Tooltip("今の種類（Typesの番号）")]
    [SerializeField] private int _currentTypeIndex;

    [Tooltip("撃つ操作をしてから弾が出るまでの秒数。0なら、JammerProfileのFire Delay（CPUと共通）を使う。Playerは、1人称の腕の突き出しの長さ（2コマ＝0.083秒）に合わせる")]
    [Min(0f)]
    [SerializeField] private float _fireDelayOverride = 0f;

    [Header("予告")]
    [Tooltip("撃つ操作をしてから弾が出るまでの、予告の秒数。CPUではこの間、狙われたPlayerの画面に「！」が出る。Playerは0にする（腕を突き出して、すぐ撃つ）。JammerProfileのFire Delayより短いとき（0など）は、予告なしでFire Delay後に出る")]
    [Min(0f)]
    [SerializeField] private float _warningDuration = 0f;

    [Header("デバッグ")]
    [SerializeField] private bool _showDebugLogs = true;

    private float _fireIntervalTimer;
    private float _reloadElapsed;
    private bool _isInitialized;

    // 構えている弾の種類（構えていなければnull）と、弾が出るまでの残り秒数。
    private JammerTypeProfile _pendingType;
    private float _pendingTimer;

    // 構え始めたときの、弾が出るまでの秒数（FireProgressの計算に使う）。
    private float _pendingDuration;

    // 構えている弾の分の残弾を、もう減らしたか（予告の間はまだ減らさない）。
    private bool _isPendingAmmoSpent;

    public IReadOnlyList<JammerTypeProfile> Types => _types;

    public int CurrentTypeIndex => _currentTypeIndex;

    public JammerTypeProfile CurrentType => _currentTypeIndex >= 0 && _currentTypeIndex < _types.Count ? _types[_currentTypeIndex] : null;

    public int Ammo { get; private set; }

    public int MaxAmmo => _profile != null ? _profile.MaxAmmo : 0;

    // 次の1発が回復するまでの残り秒数。満タンなら0。
    public float ReloadRemainingTime => _profile != null && Ammo < MaxAmmo ? Mathf.Max(0f, _profile.ReloadDuration - _reloadElapsed) : 0f;

    // 次の1発の回復の進み（0～1）。満タンなら0。残弾のUIが読む。
    public float ReloadProgress => _profile != null && _profile.ReloadDuration > 0f && Ammo < MaxAmmo ? Mathf.Clamp01(_reloadElapsed / _profile.ReloadDuration) : 0f;

    private float FireDelay => _fireDelayOverride > 0f ? _fireDelayOverride : _profile.FireDelay;

    // 弾を出す前の、予告・構えの間か。
    public bool IsFirePending => _pendingType != null;

    // 予告・構えの進み（0：撃つ操作をした瞬間～1：弾が出る瞬間）。構えていなければ0。1人称の腕が読む。
    public float FireProgress => _pendingType == null ? 0f : _pendingDuration > 0f ? Mathf.Clamp01(1f - _pendingTimer / _pendingDuration) : 1f;

    // 弾を出す位置。nullなら、JammerProfileのSpawn Offsetの位置から出す。
    public Transform Muzzle { get; set; }

    // 予告・構えの間に狙っているレーサー。構えていない・リングを狙っている・標的がいないときはnull。警告のUIが読む。
    public IReadOnlyRacerData PendingTarget { get; private set; }

    // 弾を撃った瞬間（標的がいなくて撃てなかったときは出ない）。引数は弾の種類。発射音などの演出に使う。
    // UnityEngine.Objectと名前がぶつからないよう、usingは足さずにSystem.Actionと書く。
    public event System.Action<JammerTypeProfile> Fired;

    // 残弾を減らして構えに入った瞬間（弾が出るFire Delay前。発射のアニメーションが始まるのと同じとき）。通信相手の画面へ知らせるのに使う。
    public event System.Action FireStarted;

    // 今撃てるか（残弾があり、発射間隔が過ぎていて、種類・弾のプレハブが設定されている）。標的がいるかは含めない。CPUの判断が読む。
    public bool CanFire => _profile != null && _profile.ProjectilePrefab != null && CurrentType != null && _pendingType == null && Ammo > 0 && _fireIntervalTimer <= 0f;

    private void Awake()
    {
        ResetAmmo();
    }

    // 種類を切り替える。残弾はそのまま。
    public void SelectType(int index)
    {
        if (index < 0 || index >= _types.Count)
        {
            return;
        }

        _currentTypeIndex = index;
        Log($"妨害弾の種類を切り替えた（{CurrentType?.DisplayName}）");
    }

    // 満タンの状態に戻す。
    public void ResetAmmo()
    {
        Ammo = MaxAmmo;
        _fireIntervalTimer = 0f;
        _reloadElapsed = 0f;
        ClearPendingFire();
        _isInitialized = true;
    }

    // owner：撃つレーサー（自分）、racers：参加者全員、ownerGuide：自分のコースのガイド。
    // firePressed：このTickで撃つか（入力のJammerPressed。スタン中などはレーサー側がfalseにして渡す）。押していなくても、再装填は進む。
    public void Tick(float deltaTime, IReadOnlyRacerData owner, IReadOnlyList<IReadOnlyRacerData> racers, ICourseGuide ownerGuide, bool firePressed)
    {
        if (_profile == null)
        {
            return;
        }

        if (!_isInitialized)
        {
            ResetAmmo();
        }

        TickReload(deltaTime);
        TickPendingFire(deltaTime, owner, racers, ownerGuide);

        if (firePressed)
        {
            TryFire(owner, racers, ownerGuide);
        }
    }

    // 構えをやめて、残弾を戻す（スタンしたときなど）。構えていなければ何もしない。
    public void CancelPendingFire()
    {
        if (_pendingType == null)
        {
            return;
        }

        Log($"妨害弾（{_pendingType.DisplayName}）の発射を取りやめた");
        if (_isPendingAmmoSpent)
        {
            Ammo = Mathf.Min(Ammo + 1, MaxAmmo);
        }

        ClearPendingFire();
    }

    private void ClearPendingFire()
    {
        _pendingType = null;
        _isPendingAmmoSpent = false;
        PendingTarget = null;
    }

    private void TickPendingFire(float deltaTime, IReadOnlyRacerData owner, IReadOnlyList<IReadOnlyRacerData> racers, ICourseGuide ownerGuide)
    {
        if (_pendingType == null)
        {
            return;
        }

        _pendingTimer -= deltaTime;
        PendingTarget = _pendingType.TargetsRing ? null : FindRacerTarget(owner, racers);

        if (!_isPendingAmmoSpent)
        {
            // 予告の間に標的がいなくなったら、その場でやめる。
            if (!HasTarget(_pendingType, owner, racers, ownerGuide))
            {
                CancelPendingFire();
                return;
            }

            if (_pendingTimer <= FireDelay)
            {
                Ammo--;
                _isPendingAmmoSpent = true;
                FireStarted?.Invoke();
            }
        }

        if (_pendingTimer <= 0f)
        {
            ReleasePendingFire(owner, racers, ownerGuide);
        }
    }

    private void TickReload(float deltaTime)
    {
        _fireIntervalTimer = Mathf.Max(0f, _fireIntervalTimer - deltaTime);
        if (Ammo >= MaxAmmo)
        {
            _reloadElapsed = 0f;
            return;
        }

        _reloadElapsed += deltaTime;
        if (_reloadElapsed >= _profile.ReloadDuration)
        {
            _reloadElapsed = 0f;
            Ammo++;
        }
    }

    private void TryFire(IReadOnlyRacerData owner, IReadOnlyList<IReadOnlyRacerData> racers, ICourseGuide ownerGuide)
    {
        JammerTypeProfile type = CurrentType;
        if (type == null || _profile.ProjectilePrefab == null)
        {
            Log("妨害弾を撃てない（種類か、弾のプレハブが未設定）");
            return;
        }

        if (_pendingType != null || Ammo <= 0 || _fireIntervalTimer > 0f)
        {
            Log($"妨害弾を撃てない（残弾 {Ammo}/{MaxAmmo}、次に撃てるまで {_fireIntervalTimer:F1}秒）");
            return;
        }

        if (!HasTarget(type, owner, racers, ownerGuide))
        {
            Log($"妨害弾（{type.DisplayName}）を撃てない（{(type.TargetsRing ? "前に標的のリングが無い" : "自分より順位が高いレーサーがいない")}）");
            return;
        }

        _fireIntervalTimer = _profile.FireInterval;
        _pendingType = type;
        _pendingDuration = Mathf.Max(_warningDuration, FireDelay);
        _pendingTimer = _pendingDuration;
        TickPendingFire(0f, owner, racers, ownerGuide);
    }

    private static bool HasTarget(JammerTypeProfile type, IReadOnlyRacerData owner, IReadOnlyList<IReadOnlyRacerData> racers, ICourseGuide ownerGuide)
    {
        return type.TargetsRing ? FindRingTarget(owner.Transform, ownerGuide) != null : FindRacerTarget(owner, racers) != null;
    }

    // 構えていた弾を出す。標的・位置・向きは、弾が出る瞬間のものを使う（構えている間に標的がいなくなったら、残弾を戻す）。
    private void ReleasePendingFire(IReadOnlyRacerData owner, IReadOnlyList<IReadOnlyRacerData> racers, ICourseGuide ownerGuide)
    {
        JammerTypeProfile type = _pendingType;
        Transform ownerTransform = owner.Transform;
        Vector3 forward = ownerTransform.forward;
        Vector3 position = Muzzle != null
            ? Muzzle.position
            : ownerTransform.position
                + forward * _profile.SpawnForwardOffset
                + ownerTransform.right * _profile.SpawnRightOffset
                + ownerTransform.up * _profile.SpawnUpOffset;

        if (type.TargetsRing)
        {
            IJammerTarget ring = FindRingTarget(ownerTransform, ownerGuide);
            if (ring == null)
            {
                CancelPendingFire();
                return;
            }

            CreateProjectile(position, forward).LaunchAtObject(_profile, type, owner, ring, ownerGuide, forward);
            Log($"妨害弾（{type.DisplayName}）を発射 標的 {(ring as Object)?.name} 残弾 {Ammo}/{MaxAmmo}");
        }
        else
        {
            IReadOnlyRacerData target = FindRacerTarget(owner, racers);
            if (target == null)
            {
                CancelPendingFire();
                return;
            }

            CreateProjectile(position, forward).LaunchAtRacer(_profile, type, owner, target, racers, ownerGuide, forward);
            Log($"妨害弾（{type.DisplayName}）を発射 標的 {target.DisplayName} 残弾 {Ammo}/{MaxAmmo}");
        }

        ClearPendingFire();
        Fired?.Invoke(type);
    }

    private JammerProjectile CreateProjectile(Vector3 position, Vector3 forward)
    {
        return Instantiate(_profile.ProjectilePrefab, position, Quaternion.LookRotation(forward));
    }

    // 自分より順位が高いレーサーのうち、コース上の距離が一番近いレーサー。ゴール済みは含めない。いなければnull。
    private static IReadOnlyRacerData FindRacerTarget(IReadOnlyRacerData owner, IReadOnlyList<IReadOnlyRacerData> racers)
    {
        IReadOnlyRacerData nearest = null;
        float nearestGap = float.MaxValue;

        foreach (IReadOnlyRacerData racer in racers)
        {
            if (racer.RacerId == owner.RacerId || racer.IsFinished || racer.CurrentRank >= owner.CurrentRank)
            {
                continue;
            }

            float gap = Mathf.Abs(racer.DistanceOnCourse - owner.DistanceOnCourse);
            if (gap < nearestGap)
            {
                nearestGap = gap;
                nearest = racer;
            }
        }

        return nearest;
    }

    // シーンの加速リングのうち、自分より前（コースの前向きに対して前方）にあり、一番近い、妨害弾を受けられるもの。いなければnull。
    private static IJammerTarget FindRingTarget(Transform ownerTransform, ICourseGuide ownerGuide)
    {
        Vector3 position = ownerTransform.position;
        Vector3 courseForward = ownerGuide != null ? ownerGuide.GetForward(position) : ownerTransform.forward;
        IJammerTarget nearest = null;
        float nearestSqrDistance = float.MaxValue;

        foreach (IJammerTarget ring in JammerTargetRegistry.Targets)
        {
            if (ring == null || !ring.CanReceiveJammer)
            {
                continue;
            }

            Vector3 toRing = ring.JammerAimPosition - position;
            if (Vector3.Dot(toRing, courseForward) <= 0f)
            {
                continue;
            }

            float sqrDistance = toRing.sqrMagnitude;
            if (sqrDistance < nearestSqrDistance)
            {
                nearestSqrDistance = sqrDistance;
                nearest = ring;
            }
        }

        return nearest;
    }

    // 今撃ったときに狙うレーサー（FindRacerTargetと同じ）。いなければnull。HUDの照準が読む。
    public static IReadOnlyRacerData PeekRacerTarget(IReadOnlyRacerData owner, IReadOnlyList<IReadOnlyRacerData> racers)
    {
        return FindRacerTarget(owner, racers);
    }

    // 今撃ったときに狙うリング（FindRingTargetと同じ）。いなければnull。HUDの照準が読む。
    public static IJammerTarget PeekRingTarget(Transform ownerTransform, ICourseGuide ownerGuide)
    {
        return FindRingTarget(ownerTransform, ownerGuide);
    }

    private void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"JammerLauncher: {message}", this);
        }
    }
}
