using System.Collections.Generic;
using AT_Murayama.PlayerAnimation;
using UnityEngine;

// オンライン対戦の相手のプレイヤー（IRacer）。自分では計算せず、NetworkSessionに届いた相手の状態を補間して動くだけ。
// RaceManagerのCPUの欄に入れて参加させる（NetworkRaceBootstrapperが差し替える）ので、順位・ミニマップなどは今の仕組みのまま相手も対象になる。
// 見た目は、Visual Prefab（CPURacer.prefabなど）を子に作り、計算・当たり判定の部品を外して使う（モデル・Animator・アニメーションの制御だけ残す）。
// 段階1では、相手との接触・ブーストの体当たり・妨害弾は扱わない（すり抜ける）。
public class RemoteRacer : MonoBehaviour, IRacer
{
    [Tooltip("見た目に使うレーサーのPrefab（CPURacer.prefabなど）。計算・当たり判定の部品は起動時に外す。未設定なら見た目なし")]
    [SerializeField] private GameObject _visualPrefab;

    [Header("補間")]
    [Tooltip("届いた状態を、この秒数だけ遅らせて表示する（届く間隔のばらつきを吸収する）。短いほど遅れは少ないが、カクつきやすい")]
    [SerializeField] private float _interpolationDelay = 0.1f;

    [Tooltip("状態が途切れたとき、最後の速度で先へ動かし続ける最大の秒数")]
    [SerializeField] private float _maxExtrapolationTime = 0.2f;

    [Header("デバッグ")]
    [SerializeField] private bool _showDebugLogs = true;

    private int _slot = -1;
    private NetworkRacerSnapshot _current;
    private bool _hasReceived;

    public Transform Transform => transform;

    public bool IsBoosting => _current.IsBoosting;

    public bool IsShielding => _current.IsShielding;

    public bool IsStunned => _current.IsStunned;

    // 相手のSlot。NetworkRaceBootstrapperが設定する。
    public void SetSlot(int slot)
    {
        _slot = slot;
        name = NetworkSession.GetPlayerName(slot);
    }

    public void PlaceAt(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        _current = new NetworkRacerSnapshot { Position = position, Rotation = rotation };
    }

    // 位置はUpdateで毎フレーム合わせるので、Tickでは何もしない（カウントダウン中・ポーズ中も相手の位置は届いたとおりに出す）。
    public void Tick(float deltaTime, IReadOnlyRacerData data)
    {
    }

    private void Awake()
    {
        CreateVisual();
    }

    private void Update()
    {
        NetworkSession session = NetworkSession.Current;
        if (session == null || _slot < 0)
        {
            return;
        }

        IReadOnlyList<NetworkRacerSnapshot> snapshots = session.GetSnapshots(_slot);
        if (snapshots.Count == 0)
        {
            return;
        }

        if (!_hasReceived)
        {
            _hasReceived = true;
            Log("相手の状態が届き始めました");
        }

        _current = Sample(snapshots, session.ServerTime - _interpolationDelay);
        transform.SetPositionAndRotation(_current.Position, _current.Rotation);
    }

    // renderTimeの前後の2つの間を補間する。renderTimeが最新より先なら、最後の2つの速度で少しだけ先へ動かす。
    private NetworkRacerSnapshot Sample(IReadOnlyList<NetworkRacerSnapshot> snapshots, double renderTime)
    {
        int count = snapshots.Count;
        if (count == 1 || renderTime <= snapshots[0].ServerTime)
        {
            return snapshots[0];
        }

        for (int i = count - 1; i > 0; i--)
        {
            NetworkRacerSnapshot older = snapshots[i - 1];
            NetworkRacerSnapshot newer = snapshots[i];
            if (renderTime < older.ServerTime)
            {
                continue;
            }

            if (renderTime <= newer.ServerTime)
            {
                float t = (float)((renderTime - older.ServerTime) / (newer.ServerTime - older.ServerTime));
                return Lerp(older, newer, t);
            }

            // 最新より先：途切れている間だけ先へ動かす。
            double span = newer.ServerTime - older.ServerTime;
            if (span <= 0d)
            {
                return newer;
            }

            double ahead = System.Math.Min(renderTime - newer.ServerTime, _maxExtrapolationTime);
            return Lerp(older, newer, (float)(1d + ahead / span));
        }

        return snapshots[count - 1];
    }

    // tが1を超えるときは、位置だけ先へ伸ばす（向きは新しい方のまま）。ボタンの状態は新しい方を使う。
    private static NetworkRacerSnapshot Lerp(NetworkRacerSnapshot a, NetworkRacerSnapshot b, float t)
    {
        NetworkRacerSnapshot result = b;
        result.Position = Vector3.LerpUnclamped(a.Position, b.Position, t);
        result.Rotation = Quaternion.Slerp(a.Rotation, b.Rotation, Mathf.Clamp01(t));
        return result;
    }

    // 子に見た目を作る。止めた親の下に作るとAwakeが呼ばれないので、その間に計算・当たり判定の部品を外してから動かす。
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
        StripVisual(visual);

        visual.transform.SetParent(transform, false);
        Destroy(holder);
    }

    // アニメーションの制御（RacerAnimationController）以外のスクリプトを外し、Colliderを止める。カメラ・AudioListenerがあれば止める。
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

        foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
        {
            collider.enabled = false;
        }

        foreach (Rigidbody body in visual.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
            body.detectCollisions = false;
        }

        var remaining = new List<MonoBehaviour>();
        foreach (MonoBehaviour behaviour in visual.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour != null && !(behaviour is RacerAnimationController))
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

                if (IsRequiredByOthers(behaviour, remaining))
                {
                    continue;
                }

                DestroyImmediate(behaviour);
                remaining.RemoveAt(i);
            }
        }

        if (remaining.Count > 0)
        {
            Debug.LogWarning($"RemoteRacer: 見た目から外せなかった部品があります（{remaining.Count}個）。先頭：{remaining[0].GetType().Name}", remaining[0]);
        }
    }

    private static bool IsRequiredByOthers(MonoBehaviour target, List<MonoBehaviour> others)
    {
        System.Type targetType = target.GetType();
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

    private static bool IsAssignable(System.Type required, System.Type actual)
    {
        return required != null && required.IsAssignableFrom(actual);
    }

    private void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"RemoteRacer({name}): {message}", this);
        }
    }
}
