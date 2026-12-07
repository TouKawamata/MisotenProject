using System.Collections.Generic;
using UnityEngine;

// オンライン対戦で、ネットワークの番号（NetworkRacerIds）とこの機械のレーサーの対応表。NetworkRaceBootstrapperが作る。
// ・Owned：この機械が担当するレーサー（プレイヤーのPCなら自分のPlayer、サーバーならCPU）。効果はここにだけかける。
// ・Proxies：担当しないレーサーの代役（RemoteRacer）。
public class NetworkRacerTable
{
    private readonly Dictionary<int, RacerManagerBase> _owned = new Dictionary<int, RacerManagerBase>();
    private readonly Dictionary<int, RemoteRacer> _proxies = new Dictionary<int, RemoteRacer>();
    private readonly Dictionary<Transform, int> _idByTransform = new Dictionary<Transform, int>();
    private readonly RaceManager _raceManager;

    public NetworkRacerTable(RaceManager raceManager)
    {
        _raceManager = raceManager;
    }

    public IReadOnlyDictionary<int, RacerManagerBase> Owned => _owned;

    public IReadOnlyDictionary<int, RemoteRacer> Proxies => _proxies;

    public void AddOwned(int racerId, RacerManagerBase racer)
    {
        _owned[racerId] = racer;
        _idByTransform[racer.Transform] = racerId;
    }

    public void AddProxy(RemoteRacer proxy)
    {
        _proxies[proxy.RacerId] = proxy;
        _idByTransform[proxy.transform] = proxy.RacerId;
    }

    // 代役の番号が変わった（RemoteRacer.ChangeRacerIdの後に呼ぶ）。
    public void RemapProxy(RemoteRacer proxy, int oldRacerId)
    {
        if (_proxies.TryGetValue(oldRacerId, out RemoteRacer current) && current == proxy)
        {
            _proxies.Remove(oldRacerId);
        }

        AddProxy(proxy);
    }

    public bool TryGetOwned(int racerId, out RacerManagerBase racer)
    {
        return _owned.TryGetValue(racerId, out racer) && racer != null;
    }

    public bool TryGetProxy(int racerId, out RemoteRacer proxy)
    {
        return _proxies.TryGetValue(racerId, out proxy) && proxy != null;
    }

    // レーサーの番号。この表に無ければNone。
    public int GetId(Transform racerTransform)
    {
        return racerTransform != null && _idByTransform.TryGetValue(racerTransform, out int racerId) ? racerId : NetworkRacerIds.None;
    }

    // RaceManagerのRacerData（順位・距離など）。見つからなければnull。
    public IReadOnlyRacerData GetRacerData(int racerId)
    {
        Transform racerTransform = null;
        if (TryGetOwned(racerId, out RacerManagerBase owned))
        {
            racerTransform = owned.Transform;
        }
        else if (TryGetProxy(racerId, out RemoteRacer proxy))
        {
            racerTransform = proxy.transform;
        }

        if (racerTransform == null)
        {
            return null;
        }

        foreach (IReadOnlyRacerData data in _raceManager.Racers)
        {
            if (data.Transform == racerTransform)
            {
                return data;
            }
        }

        return null;
    }

    // コースのガイド（代役は持たないので、ほかのレーサーの弾を作るときに使う）。担当のレーサーのものを1つ返す。
    public ICourseGuide GetAnyGuide()
    {
        foreach (RacerManagerBase racer in _owned.Values)
        {
            if (racer != null && racer.CourseGuide != null)
            {
                return racer.CourseGuide;
            }
        }

        return null;
    }
}
