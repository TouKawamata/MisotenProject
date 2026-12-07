using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

// オンライン対戦の妨害弾のやりとり（段階2）。NetworkRaceBootstrapperが作り、毎フレームTickを呼ぶ。
// 当たりは当てられた側のPCで決める（飛んでくる弾を見てシールドを張れるように）。
// ・自分が撃った：JammerLauncherのFiredで、今作られた弾を探し、種類・位置・向き（リングを狙う弾なら標的のリングの位置）を相手へ送る。
//   自分のPCの弾は見た目だけ（相手＝RemoteRacerに当たっても効果は出ない）。
// ・相手が撃った：同じ弾を自分のPCに作る（撃ち主は相手、標的は自分のPlayer）。この弾が自分のPlayerに当たると、今のコードのまま効果を受け
//   （シールドで防ぐこともできる）、撃ち主の相手（RemoteRacer）へ結果が知らされるので、それを相手へ送り返す。
// ・結果が届いた：自分のPlayerのNotifyJammerLandedを呼ぶ（当てたときの音・ゲージの増加が今のまま動く）。
// ・リング：自分の撃った弾の標的のリングが減速リングに変わったら相手へ知らせ、相手のPCでも同じリングを変える
//   （相手のPCにも同じ弾が飛ぶので、ほとんどは向こうでも当たるが、念のためそろえる）。
public class NetworkRemoteJammer : IDisposable
{
    // 相手から届いたリングの位置と、自分のPCのリングの位置がこの距離（m）以内なら、同じリングとみなす。
    private const float RingMatchDistance = 3f;

    private readonly NetworkSession _session;
    private readonly RaceManager _raceManager;
    private readonly PlayerManager _playerManager;
    private readonly RemoteRacer _remoteRacer;
    private readonly JammerProfile _profile;
    private readonly JammerLauncher _launcher;
    private readonly Action<string> _log;

    // 自分のPCにある弾（今作られた弾を見分けるため）。
    private readonly HashSet<int> _knownProjectiles = new HashSet<int>();

    // 自分の撃った、リングを狙う弾の標的と、見張りをやめる時刻（Time.time）。
    private readonly List<(IJammerTarget Ring, float Until)> _watchedRings = new List<(IJammerTarget Ring, float Until)>();

    public NetworkRemoteJammer(NetworkSession session, RaceManager raceManager, PlayerManager playerManager, RemoteRacer remoteRacer,
        JammerProfile profile, Action<string> log)
    {
        _session = session;
        _raceManager = raceManager;
        _playerManager = playerManager;
        _remoteRacer = remoteRacer;
        _profile = profile;
        _launcher = playerManager.JammerLauncher;
        _log = log;

        if (_launcher != null)
        {
            _launcher.Fired += OnLocalFired;
        }
        else
        {
            Debug.LogWarning("NetworkRemoteJammer: PlayerにJammer Launcherが無いため、妨害弾のやりとりはしません");
        }

        if (_profile == null)
        {
            Debug.LogWarning("NetworkRemoteJammer: Jammer Profile が見つからないため、相手の撃った妨害弾を作れません");
        }

        _session.JammerFireReceived += OnRemoteFired;
        _session.JammerResultReceived += OnResultReceived;
        _session.RingSwapReceived += OnRingSwapReceived;
        _remoteRacer.JammerLandedReported += OnRemoteJammerLanded;
    }

    public void Dispose()
    {
        if (_launcher != null)
        {
            _launcher.Fired -= OnLocalFired;
        }

        _session.JammerFireReceived -= OnRemoteFired;
        _session.JammerResultReceived -= OnResultReceived;
        _session.RingSwapReceived -= OnRingSwapReceived;
        if (_remoteRacer != null)
        {
            _remoteRacer.JammerLandedReported -= OnRemoteJammerLanded;
        }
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
                _log($"自分の妨害弾で減速リングに変わったリングを、相手へ知らせました（{(ring as Object)?.name}）");
                _watchedRings.RemoveAt(i);
                continue;
            }

            if (now > until)
            {
                _watchedRings.RemoveAt(i);
            }
        }
    }

    // ===== 自分が撃った =====

    // JammerLauncherは、弾を作って飛ばし始めた後にFiredを出すので、ここで今作られた弾が見つかる。
    private void OnLocalFired(JammerTypeProfile type)
    {
        JammerProjectile projectile = FindNewProjectile();
        if (projectile == null)
        {
            Debug.LogWarning("NetworkRemoteJammer: 撃った妨害弾が見つからないため、相手へ送れませんでした");
            return;
        }

        int typeIndex = IndexOfType(type);
        if (typeIndex < 0)
        {
            return;
        }

        Transform projectileTransform = projectile.transform;
        var fire = new NetworkJammerFire
        {
            TypeIndex = typeIndex,
            Position = projectileTransform.position,
            Direction = projectileTransform.forward,
            TargetsRing = type.TargetsRing,
        };

        if (type.TargetsRing)
        {
            IJammerTarget ring = FindRingTarget();
            if (ring == null)
            {
                Debug.LogWarning("NetworkRemoteJammer: 撃った妨害弾の標的のリングが見つからないため、相手へ送れませんでした");
                return;
            }

            fire.RingPosition = ring.JammerAimPosition;
            _watchedRings.Add((ring, Time.time + (_profile != null ? _profile.Lifetime : 10f)));
        }

        _session.SendJammerFire(fire);
        _log($"妨害弾（{type.DisplayName}）を撃ったことを相手へ送りました");
    }

    // 自分のPCの弾のうち、前に見ていなかったもの。見た弾の一覧は、今ある弾で作り直す（消えた弾を残さない）。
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

    // JammerLauncherと同じ選び方：自分より前（コースの前向き）にある一番近い、まだ加速リングのもの。
    private IJammerTarget FindRingTarget()
    {
        Vector3 position = _playerManager.Transform.position;
        ICourseGuide guide = _playerManager.CourseGuide;
        Vector3 forward = guide != null ? guide.GetForward(position) : _playerManager.Transform.forward;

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

    // ===== 相手が撃った =====

    private void OnRemoteFired(int slot, NetworkJammerFire fire)
    {
        JammerTypeProfile type = GetJammerType(fire.TypeIndex);
        if (type == null || _profile == null || _profile.ProjectilePrefab == null)
        {
            return;
        }

        IReadOnlyRacerData owner = _remoteRacer.Data;
        IReadOnlyRacerData player = _raceManager.PlayerData;
        if (owner == null || player == null)
        {
            Debug.LogWarning("NetworkRemoteJammer: レースが始まる前の妨害弾は作れません");
            return;
        }

        Vector3 direction = fire.Direction.sqrMagnitude > 0f ? fire.Direction.normalized : Vector3.forward;
        if (fire.TargetsRing)
        {
            IJammerTarget ring = FindRingNear(fire.RingPosition);
            if (ring == null)
            {
                _log($"相手の妨害弾（{type.DisplayName}）の標的のリングが、自分のPCでは見つからない（もう減速リング）ので作りません");
                return;
            }

            CreateProjectile(fire.Position, direction).LaunchAtObject(_profile, type, owner, ring, _playerManager.CourseGuide, direction);
            _log($"相手の妨害弾（{type.DisplayName}）を作りました（標的：リング {(ring as Object)?.name}）");
            return;
        }

        if (player.IsFinished)
        {
            return;
        }

        CreateProjectile(fire.Position, direction).LaunchAtRacer(_profile, type, owner, player, _raceManager.Racers, _playerManager.CourseGuide, direction);
        _log($"相手の妨害弾（{type.DisplayName}）を作りました（標的：自分）");
    }

    private JammerProjectile CreateProjectile(Vector3 position, Vector3 direction)
    {
        JammerProjectile projectile = Object.Instantiate(_profile.ProjectilePrefab, position, Quaternion.LookRotation(direction));
        _knownProjectiles.Add(projectile.GetInstanceID());
        return projectile;
    }

    // 相手の撃った弾（自分のPCに作ったもの）が、自分のPlayerに当たった。結果を相手へ送り返す。
    private void OnRemoteJammerLanded(JammerTypeProfile type, EJammerHitResult result)
    {
        int typeIndex = IndexOfType(type);
        if (typeIndex < 0)
        {
            return;
        }

        _session.SendJammerResult(new NetworkJammerResult { TypeIndex = typeIndex, Result = result });
        _log($"相手の妨害弾（{type.DisplayName}）が自分に当たった（{result}）ことを相手へ送りました");
    }

    // ===== 結果・リング =====

    // 自分の撃った弾が、相手のPCで相手に当たった。
    private void OnResultReceived(int slot, NetworkJammerResult result)
    {
        JammerTypeProfile type = GetJammerType(result.TypeIndex);
        if (type == null)
        {
            return;
        }

        IJammerShooter shooter = _playerManager;
        shooter.NotifyJammerLanded(type, result.Result);
        _log($"自分の妨害弾（{type.DisplayName}）が相手に当たった：{result.Result}");
    }

    private void OnRingSwapReceived(int slot, Vector3 ringPosition)
    {
        IJammerTarget ring = FindRingNear(ringPosition);
        if (ring == null)
        {
            return;
        }

        ring.ReceiveJammer(FindRingType());
        _log($"相手の妨害弾で、リング {(ring as Object)?.name} を減速リングに変えました");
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

    private JammerTypeProfile FindRingType()
    {
        if (_launcher == null)
        {
            return null;
        }

        foreach (JammerTypeProfile type in _launcher.Types)
        {
            if (type != null && type.TargetsRing)
            {
                return type;
            }
        }

        return null;
    }

    private int IndexOfType(JammerTypeProfile type)
    {
        if (_launcher == null || type == null)
        {
            return -1;
        }

        for (int i = 0; i < _launcher.Types.Count; i++)
        {
            if (_launcher.Types[i] == type)
            {
                return i;
            }
        }

        Debug.LogWarning($"NetworkRemoteJammer: 妨害弾の種類 {type.DisplayName} がPlayerのJammer LauncherのTypesにありません");
        return -1;
    }

    private JammerTypeProfile GetJammerType(int index)
    {
        if (_launcher == null || index < 0 || index >= _launcher.Types.Count)
        {
            Debug.LogWarning($"NetworkRemoteJammer: 妨害弾の種類の番号 {index} がPlayerのJammer LauncherのTypesにありません");
            return null;
        }

        return _launcher.Types[index];
    }
}
