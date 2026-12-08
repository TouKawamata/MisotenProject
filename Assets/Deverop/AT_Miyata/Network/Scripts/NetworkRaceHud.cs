using System.Collections.Generic;
using UnityEngine;

// オンライン対戦の状態の表示（仮。OnGUI）。左上に接続の状態、誰かがゴールしたらサーバーが確定した順位を出す。
// 順位はゴールした本人のPCで測ったタイムで決める（相手の画面上のゴールの瞬間は、通信の分だけ遅れて見えるため）。
public class NetworkRaceHud : MonoBehaviour
{
    [Tooltip("画面の高さ1080に対する、文字の大きさの倍率")]
    [SerializeField] private float _guiScale = 1.5f;

    private readonly List<int> _order = new List<int>();

    private void OnGUI()
    {
        NetworkSession session = NetworkSession.Current;
        if (session == null || session.Role != ENetworkRole.Client || session.LocalSlot < 0)
        {
            return;
        }

        float scale = Screen.height / 1080f * _guiScale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        GUILayout.BeginArea(new Rect(10f, 10f, 420f, 300f));
        int localSlot = session.LocalSlot;
        int remoteSlot = localSlot == 0 ? 1 : 0;
        GUILayout.Label($"オンライン：{NetworkSession.GetPlayerName(localSlot)}（自分）");
        if (!session.IsRunning)
        {
            GUILayout.Label(session.StatusText);
        }
        else if (!session.IsSlotConnected(remoteSlot))
        {
            GUILayout.Label($"{NetworkSession.GetPlayerName(remoteSlot)} はつながっていません");
        }

        DrawResults(session, localSlot);
        GUILayout.EndArea();
    }

    // ゴールした人をタイム順に、まだの人をその後に並べる。
    private void DrawResults(NetworkSession session, int localSlot)
    {
        _order.Clear();
        bool hasAnyFinished = false;
        for (int slot = 0; slot < NetworkSession.MaxPlayers; slot++)
        {
            _order.Add(slot);
            hasAnyFinished |= !float.IsNaN(session.GetFinishTime(slot));
        }

        if (!hasAnyFinished)
        {
            return;
        }

        _order.Sort((a, b) => CompareRank(session, a, b));

        GUILayout.Space(10f);
        GUILayout.Label("結果", GUI.skin.box);
        foreach (int slot in _order)
        {
            int rank = session.GetConfirmedRank(slot);
            float time = session.GetFinishTime(slot);
            string rankText = rank > 0 ? $"{rank}位" : "－";
            string you = slot == localSlot ? "（自分）" : "";
            string timeText = float.IsNaN(time) ? "走行中" : rank > 0 ? $"{time:F2}秒" : $"{time:F2}秒（確定待ち）";
            GUILayout.Label($"{rankText} {NetworkSession.GetPlayerName(slot)}{you}  {timeText}");
        }
    }

    // 確定した順位 → 確定待ち（ゴールした時刻の順）→ 走行中、の順に並べる。
    private static int CompareRank(NetworkSession session, int a, int b)
    {
        int rankA = session.GetConfirmedRank(a);
        int rankB = session.GetConfirmedRank(b);
        if ((rankA > 0) != (rankB > 0))
        {
            return rankA > 0 ? -1 : 1;
        }

        if (rankA > 0)
        {
            return rankA.CompareTo(rankB);
        }

        double timeA = session.GetFinishServerTime(a);
        double timeB = session.GetFinishServerTime(b);
        bool isFinishedA = !double.IsNaN(timeA);
        bool isFinishedB = !double.IsNaN(timeB);
        if (isFinishedA != isFinishedB)
        {
            return isFinishedA ? -1 : 1;
        }

        return isFinishedA ? timeA.CompareTo(timeB) : a.CompareTo(b);
    }
}
