using System.Collections.Generic;
using UnityEngine;

// 妨害弾の発射台。レーサー（Player／CPU）のプレハブに付け、RacerManagerBaseのJammer Launcherに入れる（ゴール前のTickごとにTickが呼ばれる）。
// 残弾・発射間隔・再装填を管理し、入力の「撃つ」（IRaceInput.JammerPressed。キーボードはQ）で、今の種類（Typesのうち選んでいるもの）の弾を標的へ撃つ。
// ・レーサーを狙う種類：自分より順位が高いレーサーのうち、コース上の距離が一番近いレーサー（ゴール済みは除く）
// ・リングを狙う種類：シーンの加速リング（JammerTargetRegistry）のうち、自分より前にある一番近い、まだ減速リングになっていないもの
// 標的がいなければ撃たない（弾は減らない）。弾は1発ずつ回復する（最大数より少ない間だけタイマーが進み、撃ってもリセットしない）。
// 種類の切り替えは、Inspectorのボタン（JammerLauncherEditor）かSelectTypeで行う。
public class JammerLauncher : MonoBehaviour
{
    [SerializeField] private JammerProfile _profile;

    [Tooltip("切り替えられる弾の種類。Inspectorのボタンで選ぶ")]
    [SerializeField] private List<JammerTypeProfile> _types = new List<JammerTypeProfile>();

    [Tooltip("今の種類（Typesの番号）")]
    [SerializeField] private int _currentTypeIndex;

    [Header("デバッグ")]
    [SerializeField] private bool _showDebugLogs = true;

    private float _fireIntervalTimer;
    private float _reloadElapsed;
    private bool _isInitialized;

    public IReadOnlyList<JammerTypeProfile> Types => _types;

    public int CurrentTypeIndex => _currentTypeIndex;

    public JammerTypeProfile CurrentType => _currentTypeIndex >= 0 && _currentTypeIndex < _types.Count ? _types[_currentTypeIndex] : null;

    public int Ammo { get; private set; }

    public int MaxAmmo => _profile != null ? _profile.MaxAmmo : 0;

    // 次の1発が回復するまでの残り秒数。満タンなら0。
    public float ReloadRemainingTime => _profile != null && Ammo < MaxAmmo ? Mathf.Max(0f, _profile.ReloadDuration - _reloadElapsed) : 0f;

    // 今撃てるか（残弾があり、発射間隔が過ぎていて、種類・弾のプレハブが設定されている）。標的がいるかは含めない。CPUの判断が読む。
    // 弾を撃った瞬間（標的がいなくて撃てなかったときは出ない）。引数は弾の種類。発射音などの演出に使う。
    // UnityEngine.Objectと名前がぶつからないよう、usingは足さずにSystem.Actionと書く。
    public event System.Action<JammerTypeProfile> Fired;

    public bool CanFire => _profile != null && _profile.ProjectilePrefab != null && CurrentType != null && Ammo > 0 && _fireIntervalTimer <= 0f;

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

        if (firePressed)
        {
            TryFire(owner, racers, ownerGuide);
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

        if (Ammo <= 0 || _fireIntervalTimer > 0f)
        {
            Log($"妨害弾を撃てない（残弾 {Ammo}/{MaxAmmo}、次に撃てるまで {_fireIntervalTimer:F1}秒）");
            return;
        }

        Transform ownerTransform = owner.Transform;
        Vector3 forward = ownerTransform.forward;
        Vector3 position = ownerTransform.position + forward * _profile.SpawnForwardOffset;

        if (type.TargetsRing)
        {
            IJammerTarget ring = FindRingTarget(ownerTransform.position, ownerGuide != null ? ownerGuide.GetForward(ownerTransform.position) : forward);
            if (ring == null)
            {
                Log($"妨害弾（{type.DisplayName}）を撃てない（前に標的のリングが無い）");
                return;
            }

            CreateProjectile(position, forward).LaunchAtObject(_profile, type, owner, ring, ownerGuide, forward);
            Log($"妨害弾（{type.DisplayName}）を発射 標的 {(ring as Object)?.name} 残弾 {Ammo - 1}/{MaxAmmo}");
        }
        else
        {
            IReadOnlyRacerData target = FindRacerTarget(owner, racers);
            if (target == null)
            {
                Log($"妨害弾（{type.DisplayName}）を撃てない（自分より順位が高いレーサーがいない）");
                return;
            }

            CreateProjectile(position, forward).LaunchAtRacer(_profile, type, owner, target, racers, ownerGuide, forward);
            Log($"妨害弾（{type.DisplayName}）を発射 標的 {target.DisplayName} 残弾 {Ammo - 1}/{MaxAmmo}");
        }

        Ammo--;
        _fireIntervalTimer = _profile.FireInterval;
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
    private static IJammerTarget FindRingTarget(Vector3 position, Vector3 courseForward)
    {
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

    private void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"JammerLauncher: {message}", this);
        }
    }
}
