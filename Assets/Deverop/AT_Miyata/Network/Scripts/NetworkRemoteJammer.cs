using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

// オンライン対戦の妨害弾のやりとり（段階2で作り、段階3でCPUも入るように広げた）。NetworkRaceBootstrapperが作り、毎フレームTickを呼ぶ。
// 撃った機械から全員へ知らせ、どの機械も同じ弾を作る。当たりはそれぞれの機械で決まり、効果は担当のレーサーにだけかかる
// （代役（RemoteRacer）はIgnoredを返す）ので、効果をかけるのは当てられたレーサーの担当の機械だけになる。
// ・担当のレーサー（プレイヤーのPCなら自分のPlayer、サーバーならCPU）が撃った：JammerLauncherのFiredで、今作られた弾を探し、
//   種類・位置・向き・狙っているレーサー（リングを狙う弾ならリングの位置）を全員へ送る。
// ・ほかの機械のレーサーが撃った：同じ弾をこの機械に作る（撃ち主はそのレーサーの代役）。この弾が担当のレーサーに当たると、今のコードのまま
//   効果を受け（シールドで防ぐこともできる）、撃ち主の代役へ結果が知らされるので、それを撃ったレーサーの担当の機械へ送る（Ignoredは送らない）。
// ・結果が届いた：撃ったレーサー（担当）のNotifyJammerLandedを呼ぶ（当てたときの音・ゲージの増加が今のまま動く）。
// ・リング：担当のレーサーの撃った弾の標的のリングが減速リングに変わったら全員へ知らせ、ほかの機械でも同じリングを変える。
// 弾の種類は、アセットの名前で送る（PlayerとCPUで発射台の種類の並びが違うことがあるため）。
// 撃った機械によって弾の位置が少しずつずれるので、ぎりぎりのときは機械ごとに当たる相手が変わることがある（分かっている制限）。
public class NetworkRemoteJammer : IDisposable
{
    // 届いたリングの位置と、この機械のリングの位置がこの距離（m）以内なら、同じリングとみなす。
    private const float RingMatchDistance = 3f;

    private readonly NetworkSession _session;
    private readonly RaceManager _raceManager;
    private readonly NetworkRacerTable _table;
    private readonly JammerProfile _profile;
    private readonly Action<string> _log;

    // 弾の種類（アセットの名前 → アセット）。シーンの全部の発射台（止めたものも）から集める。
    private readonly Dictionary<string, JammerTypeProfile> _typesByName = new Dictionary<string, JammerTypeProfile>();

    // 担当のレーサーの発射台と、そのFiredの受け口（外すため）。
    private readonly List<(JammerLauncher Launcher, Action<JammerTypeProfile> Handler)> _launcherHandlers = new List<(JammerLauncher, Action<JammerTypeProfile>)>();

    // 代役と、そのJammerLandedReportedの受け口（外すため）。
    private readonly List<(RemoteRacer Proxy, Action<JammerTypeProfile, EJammerHitResult> Handler)> _proxyHandlers = new List<(RemoteRacer, Action<JammerTypeProfile, EJammerHitResult>)>();

    // この機械にある弾（今作られた弾を見分けるため）。
    private readonly HashSet<int> _knownProjectiles = new HashSet<int>();

    // 担当のレーサーの撃った、リングを狙う弾の標的と、見張りをやめる時刻（Time.time）。
    private readonly List<(IJammerTarget Ring, float Until)> _watchedRings = new List<(IJammerTarget Ring, float Until)>();

    public NetworkRemoteJammer(NetworkSession session, RaceManager raceManager, NetworkRacerTable table, JammerProfile profile, Action<string> log)
    {
        _session = session;
        _raceManager = raceManager;
        _table = table;
        _log = log;

        CollectTypes();
        _profile = profile != null ? profile : FindProfile();
        if (_profile == null)
        {
            Debug.LogWarning("NetworkRemoteJammer: Jammer Profile が見つからないため、ほかの機械の撃った妨害弾を作れません");
        }

        foreach (KeyValuePair<int, RacerManagerBase> pair in _table.Owned)
        {
            JammerLauncher launcher = pair.Value.JammerLauncher;
            if (launcher == null)
            {
                continue;
            }

            int shooterId = pair.Key;
            RacerManagerBase shooter = pair.Value;
            Action<JammerTypeProfile> handler = type => OnLocalFired(shooterId, shooter, type);
            launcher.Fired += handler;
            _launcherHandlers.Add((launcher, handler));
        }

        foreach (KeyValuePair<int, RemoteRacer> pair in _table.Proxies)
        {
            // 番号は付け替わることがある（相手が来なかったとき）ので、呼ばれたときの番号を使う。
            RemoteRacer proxy = pair.Value;
            Action<JammerTypeProfile, EJammerHitResult> handler = (type, result) => OnProxyJammerLanded(proxy.RacerId, type, result);
            pair.Value.JammerLandedReported += handler;
            _proxyHandlers.Add((pair.Value, handler));
        }

        _session.JammerFireReceived += OnRemoteFired;
        _session.JammerResultReceived += OnResultReceived;
        _session.RingSwapReceived += OnRingSwapReceived;
    }

    public void Dispose()
    {
        foreach ((JammerLauncher launcher, Action<JammerTypeProfile> handler) in _launcherHandlers)
        {
            if (launcher != null)
            {
                launcher.Fired -= handler;
            }
        }

        foreach ((RemoteRacer proxy, Action<JammerTypeProfile, EJammerHitResult> handler) in _proxyHandlers)
        {
            if (proxy != null)
            {
                proxy.JammerLandedReported -= handler;
            }
        }

        _launcherHandlers.Clear();
        _proxyHandlers.Clear();
        _session.JammerFireReceived -= OnRemoteFired;
        _session.JammerResultReceived -= OnResultReceived;
        _session.RingSwapReceived -= OnRingSwapReceived;
    }

    public void Tick()
    {
        float now = Time.time;
        for (int i = _watchedRings.Count - 1; i >= 0; i--)
        {
            (IJammerTarget ring, float until) = _watchedRings[i];
            if (ring is Object ringObject && ringObject == null)
            {
                _watchedRings.RemoveAt(i);
                continue;
            }

            if (!ring.CanReceiveJammer)
            {
                _session.SendRingSwap(ring.JammerAimPosition);
                _log($"妨害弾で減速リングに変わったリングを、全員へ知らせました（{(ring as Object)?.name}）");
                _watchedRings.RemoveAt(i);
                continue;
            }

            if (now > until)
            {
                _watchedRings.RemoveAt(i);
            }
        }
    }

    // ===== 担当のレーサーが撃った =====

    // JammerLauncherは、弾を作って飛ばし始めた後にFiredを出すので、ここで今作られた弾が見つかる。
    private void OnLocalFired(int shooterId, RacerManagerBase shooter, JammerTypeProfile type)
    {
        JammerProjectile projectile = FindNewProjectile();
        if (projectile == null)
        {
            Debug.LogWarning("NetworkRemoteJammer: 撃った妨害弾が見つからないため、ほかの機械へ送れませんでした");
            return;
        }

        Transform projectileTransform = projectile.transform;
        var fire = new NetworkJammerFire
        {
            ShooterId = shooterId,
            TargetId = projectile.TargetRacer != null ? _table.GetId(projectile.TargetRacer.Transform) : NetworkRacerIds.None,
            TypeName = type.name,
            Position = projectileTransform.position,
            Direction = projectileTransform.forward,
            TargetsRing = type.TargetsRing,
        };

        if (type.TargetsRing)
        {
            IJammerTarget ring = FindRingTarget(shooter);
            if (ring == null)
            {
                Debug.LogWarning("NetworkRemoteJammer: 撃った妨害弾の標的のリングが見つからないため、ほかの機械へ送れませんでした");
                return;
            }

            fire.RingPosition = ring.JammerAimPosition;
            _watchedRings.Add((ring, Time.time + (_profile != null ? _profile.Lifetime : 10f)));
        }
        else if (fire.TargetId == NetworkRacerIds.None)
        {
            Debug.LogWarning($"NetworkRemoteJammer: {NetworkSession.GetRacerName(shooterId)} の妨害弾の標的が分からないため、ほかの機械へ送れませんでした");
            return;
        }

        _session.SendJammerFire(fire);
        _log($"{NetworkSession.GetRacerName(shooterId)} が妨害弾（{type.DisplayName}）を撃った（標的：{(type.TargetsRing ? "リング" : NetworkSession.GetRacerName(fire.TargetId))}）ことを送りました");
    }

    // この機械の弾のうち、前に見ていなかったもの。見た弾の一覧は、今ある弾で作り直す（消えた弾を残さない）。
    private JammerProjectile FindNewProjectile()
    {
        JammerProjectile[] projectiles = Object.FindObjectsByType<JammerProjectile>(FindObjectsSortMode.None);
        JammerProjectile found = null;
        foreach (JammerProjectile projectile in projectiles)
        {
            if (found == null && !_knownProjectiles.Contains(projectile.GetInstanceID()))
            {
                found = projectile;
            }
        }

        _knownProjectiles.Clear();
        foreach (JammerProjectile projectile in projectiles)
        {
            _knownProjectiles.Add(projectile.GetInstanceID());
        }

        return found;
    }

    // JammerLauncherと同じ選び方：撃ったレーサーより前（コースの前向き）にある一番近い、まだ加速リングのもの。
    private static IJammerTarget FindRingTarget(RacerManagerBase shooter)
    {
        Vector3 position = shooter.Transform.position;
        ICourseGuide guide = shooter.CourseGuide;
        Vector3 forward = guide != null ? guide.GetForward(position) : shooter.Transform.forward;

        IJammerTarget nearest = null;
        float nearestSqrDistance = float.MaxValue;
        foreach (IJammerTarget ring in JammerTargetRegistry.Targets)
        {
            if (ring == null || !ring.CanReceiveJammer)
            {
                continue;
            }

            Vector3 toRing = ring.JammerAimPosition - position;
            if (Vector3.Dot(toRing, forward) <= 0f)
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

    // ===== ほかの機械のレーサーが撃った =====

    private void OnRemoteFired(NetworkJammerFire fire)
    {
        if (_table.TryGetOwned(fire.ShooterId, out _))
        {
            return;
        }

        JammerTypeProfile type = FindType(fire.TypeName);
        if (type == null || _profile == null || _profile.ProjectilePrefab == null)
        {
            return;
        }

        IReadOnlyRacerData owner = _table.GetRacerData(fire.ShooterId);
        ICourseGuide guide = _table.GetAnyGuide();
        if (owner == null || guide == null)
        {
            Debug.LogWarning($"NetworkRemoteJammer: {NetworkSession.GetRacerName(fire.ShooterId)} の妨害弾を作れません（レースが始まる前か、撃ったレーサーが見つからない）");
            return;
        }

        Vector3 direction = fire.Direction.sqrMagnitude > 0f ? fire.Direction.normalized : Vector3.forward;
        if (fire.TargetsRing)
        {
            IJammerTarget ring = FindRingNear(fire.RingPosition);
            if (ring == null)
            {
                _log($"{NetworkSession.GetRacerName(fire.ShooterId)} の妨害弾（{type.DisplayName}）の標的のリングが、この機械では見つからない（もう減速リング）ので作りません");
                return;
            }

            CreateProjectile(fire.Position, direction).LaunchAtObject(_profile, type, owner, ring, guide, direction);
            _log($"{NetworkSession.GetRacerName(fire.ShooterId)} の妨害弾（{type.DisplayName}）を作りました（標的：リング {(ring as Object)?.name}）");
            return;
        }

        IReadOnlyRacerData target = _table.GetRacerData(fire.TargetId);
        if (target == null || target.IsFinished)
        {
            return;
        }

        CreateProjectile(fire.Position, direction).LaunchAtRacer(_profile, type, owner, target, _raceManager.Racers, guide, direction);
        _log($"{NetworkSession.GetRacerName(fire.ShooterId)} の妨害弾（{type.DisplayName}）を作りました（標的：{NetworkSession.GetRacerName(fire.TargetId)}）");
    }

    private JammerProjectile CreateProjectile(Vector3 position, Vector3 direction)
    {
        JammerProjectile projectile = Object.Instantiate(_profile.ProjectilePrefab, position, Quaternion.LookRotation(direction));
        _knownProjectiles.Add(projectile.GetInstanceID());
        return projectile;
    }

    // ほかの機械のレーサー（shooterId）の撃った弾が、この機械で何かに当たった。担当のレーサーが効果を受けたなら（Ignored以外）、撃ったレーサーの担当の機械へ送る。
    private void OnProxyJammerLanded(int shooterId, JammerTypeProfile type, EJammerHitResult result)
    {
        if (result == EJammerHitResult.Ignored || type == null)
        {
            return;
        }

        _session.SendJammerResult(new NetworkJammerResult { ShooterId = shooterId, TypeName = type.name, Result = result });
        _log($"{NetworkSession.GetRacerName(shooterId)} の妨害弾（{type.DisplayName}）が当たった（{result}）ことを送りました");
    }

    // ===== 結果・リング =====

    // 担当のレーサーの撃った弾が、ほかの機械で当たった。
    private void OnResultReceived(NetworkJammerResult result)
    {
        if (!_table.TryGetOwned(result.ShooterId, out RacerManagerBase shooter))
        {
            return;
        }

        JammerTypeProfile type = FindType(result.TypeName);
        if (type == null)
        {
            return;
        }

        IJammerShooter jammerShooter = shooter;
        jammerShooter.NotifyJammerLanded(type, result.Result);
        _log($"{NetworkSession.GetRacerName(result.ShooterId)} の妨害弾（{type.DisplayName}）が当たった：{result.Result}");
    }

    private void OnRingSwapReceived(Vector3 ringPosition)
    {
        IJammerTarget ring = FindRingNear(ringPosition);
        JammerTypeProfile ringType = FindRingType();
        if (ring == null || ringType == null)
        {
            return;
        }

        ring.ReceiveJammer(ringType);
        _log($"ほかの機械の妨害弾で、リング {(ring as Object)?.name} を減速リングに変えました");
    }

    // 位置が一番近い、まだ加速リングのリング（RingMatchDistanceより遠ければnull）。
    private static IJammerTarget FindRingNear(Vector3 position)
    {
        IJammerTarget nearest = null;
        float nearestSqrDistance = RingMatchDistance * RingMatchDistance;
        foreach (IJammerTarget ring in JammerTargetRegistry.Targets)
        {
            if (ring == null || !ring.CanReceiveJammer)
            {
                continue;
            }

            float sqrDistance = (ring.JammerAimPosition - position).sqrMagnitude;
            if (sqrDistance <= nearestSqrDistance)
            {
                nearestSqrDistance = sqrDistance;
                nearest = ring;
            }
        }

        return nearest;
    }

    // ===== 種類・設定 =====

    private void CollectTypes()
    {
        foreach (JammerLauncher launcher in Object.FindObjectsByType<JammerLauncher>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            foreach (JammerTypeProfile type in launcher.Types)
            {
                if (type != null && !_typesByName.ContainsKey(type.name))
                {
                    _typesByName.Add(type.name, type);
                }
            }
        }
    }

    private JammerTypeProfile FindType(string typeName)
    {
        if (!string.IsNullOrEmpty(typeName) && _typesByName.TryGetValue(typeName, out JammerTypeProfile type))
        {
            return type;
        }

        Debug.LogWarning($"NetworkRemoteJammer: 妨害弾の種類 '{typeName}' が、この機械のどの発射台にもありません");
        return null;
    }

    private JammerTypeProfile FindRingType()
    {
        foreach (JammerTypeProfile type in _typesByName.Values)
        {
            if (type.TargetsRing)
            {
                return type;
            }
        }

        return null;
    }

    // 他の人のスクリプトを変えずに、発射台と同じ設定のアセットを読む（Inspectorで設定していないときだけ）。
    private static JammerProfile FindProfile()
    {
        FieldInfo field = typeof(JammerLauncher).GetField("_profile", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null)
        {
            Debug.LogWarning("NetworkRemoteJammer: JammerLauncher._profile が見つかりません（名前が変わったかもしれません）。NetworkRaceBootstrapper の Jammer Profile を設定してください");
            return null;
        }

        foreach (JammerLauncher launcher in Object.FindObjectsByType<JammerLauncher>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (field.GetValue(launcher) is JammerProfile profile)
            {
                return profile;
            }
        }

        return null;
    }
}
