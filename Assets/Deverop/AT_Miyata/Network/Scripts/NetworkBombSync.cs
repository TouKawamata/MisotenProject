using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

// オンライン対戦で、爆弾（高橋さんのBomb）の爆発をそろえる（段階3）。NetworkRaceBootstrapperが作り、毎フレームTickを呼ぶ。
// ・この機械で爆発した（担当のレーサーが触れた）：全員へ知らせる。
// ・ほかの機械で爆発した：同じ爆弾（位置で見分ける）を、この機械でも爆発させる（Bomb.OnRacerEnterから。Bomb.csは変えていない）。
// 爆風の効果は、各機械が自分の担当のレーサーにだけかかる（爆弾はIGimmickRacerを探すので、代役（RemoteRacer）は対象にならない）。
// 爆弾は配置の仕組み（CourseGimmickPlacer）が作ることがあるので、ときどき探し直す。
public class NetworkBombSync : IDisposable
{
    // 届いた位置と、この機械の爆弾の位置がこの距離（m）以内なら、同じ爆弾とみなす。
    private const float MatchDistance = 3f;

    // 爆弾を探し直す間隔（秒）。
    private const float RescanInterval = 1f;

    private readonly NetworkSession _session;
    private readonly Action<string> _log;
    private readonly Dictionary<Bomb, Action<Vector3>> _handlers = new Dictionary<Bomb, Action<Vector3>>();

    private float _rescanTimer;

    // ほかの機械の知らせで爆発させている爆弾（その爆発は知らせ返さない）。
    private Bomb _explodingFromNetwork;

    public NetworkBombSync(NetworkSession session, Action<string> log)
    {
        _session = session;
        _log = log;
        _session.BombExplodedReceived += OnBombExplodedReceived;
        Rescan();
    }

    public void Dispose()
    {
        _session.BombExplodedReceived -= OnBombExplodedReceived;
        foreach (KeyValuePair<Bomb, Action<Vector3>> pair in _handlers)
        {
            if (pair.Key != null)
            {
                pair.Key.Exploded -= pair.Value;
            }
        }

        _handlers.Clear();
    }

    public void Tick()
    {
        _rescanTimer += Time.unscaledDeltaTime;
        if (_rescanTimer >= RescanInterval)
        {
            _rescanTimer = 0f;
            Rescan();
        }
    }

    private void Rescan()
    {
        foreach (Bomb bomb in Object.FindObjectsByType<Bomb>(FindObjectsSortMode.None))
        {
            if (_handlers.ContainsKey(bomb))
            {
                continue;
            }

            Bomb captured = bomb;
            Action<Vector3> handler = center => OnLocalExploded(captured, center);
            bomb.Exploded += handler;
            _handlers.Add(bomb, handler);
        }
    }

    private void OnLocalExploded(Bomb bomb, Vector3 center)
    {
        if (bomb == _explodingFromNetwork)
        {
            return;
        }

        _session.SendBombExploded(center);
        _log($"爆弾 {bomb.name} が爆発したことを知らせました");
    }

    private void OnBombExplodedReceived(Vector3 position)
    {
        Bomb bomb = FindUnexplodedBombNear(position);
        if (bomb == null)
        {
            return;
        }

        _explodingFromNetwork = bomb;
        try
        {
            // Bombは触れたレーサーを使わず爆発するので、空の接触で呼ぶ。
            var contact = default(GimmickContact);
            bomb.OnRacerEnter(in contact);
        }
        finally
        {
            _explodingFromNetwork = null;
        }

        _log($"ほかの機械で爆発した爆弾 {bomb.name} を、ここでも爆発させました");
    }

    // まだ爆発していない（当たりのColliderが有効な）爆弾のうち、一番近いもの。
    private static Bomb FindUnexplodedBombNear(Vector3 position)
    {
        Bomb nearest = null;
        float nearestSqrDistance = MatchDistance * MatchDistance;
        foreach (Bomb bomb in Object.FindObjectsByType<Bomb>(FindObjectsSortMode.None))
        {
            if (!bomb.TryGetComponent(out Collider trigger) || !trigger.enabled)
            {
                continue;
            }

            float sqrDistance = (bomb.transform.position - position).sqrMagnitude;
            if (sqrDistance <= nearestSqrDistance)
            {
                nearestSqrDistance = sqrDistance;
                nearest = bomb;
            }
        }

        return nearest;
    }
}
