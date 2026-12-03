using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

// オンライン対戦で、2人のスタートをそろえるためのIRaceIntro。RaceManagerのIntroに入れる（元のスタートの演出は Inner Intro に移す）。
// RaceManagerは配置の後にPlayAsyncを呼ぶので、ここで「準備ができた」とサーバーへ知らせ、サーバーが決めた時刻まで待ってから
// 元の演出を再生する。演出の長さは2人とも同じなので、カウントダウン・GOも同じ時刻になる。
// オンラインでないとき（NetworkSessionが無い）は、元の演出をそのまま再生する。
public class NetworkRaceStartGate : MonoBehaviour, IRaceIntro
{
    [Tooltip("元のスタートの演出（IRaceIntroを実装したコンポーネント）。未設定なら、そろえた後すぐカウントダウンを始める")]
    [SerializeField] private MonoBehaviour _innerIntro;

    [Tooltip("待っている間に出す文字")]
    [SerializeField] private string _waitingText = "相手を待っています…";

    [SerializeField] private bool _showDebugLogs = true;

    private bool _isWaiting;

    public async UniTask PlayAsync(CancellationToken token)
    {
        NetworkSession session = NetworkSession.Current;
        if (session != null && session.Role == ENetworkRole.Client)
        {
            await WaitForStartAsync(session, token);
        }

        IRaceIntro inner = _innerIntro as IRaceIntro;
        if (_innerIntro != null && inner == null)
        {
            Debug.LogError($"NetworkRaceStartGate: Inner Intro（{_innerIntro.GetType().Name}）がIRaceIntroを実装していないため、再生しません", this);
        }

        if (inner != null)
        {
            await inner.PlayAsync(token);
        }
    }

    private async UniTask WaitForStartAsync(NetworkSession session, CancellationToken token)
    {
        _isWaiting = true;
        try
        {
            session.SendReady();
            Log("準備ができたことを知らせました。スタートの時刻を待ちます");

            // サーバーが切断されたら（NetworkSessionが消えたら）待つのをやめて、そのまま始める。
            await UniTask.WaitUntil(() => NetworkSession.Current != session || session.HasRaceStartTime, cancellationToken: token);
            if (NetworkSession.Current != session)
            {
                return;
            }

            await UniTask.WaitUntil(() => NetworkSession.Current != session || session.ServerTime >= session.RaceStartServerTime, cancellationToken: token);
            Log($"スタート（サーバーの時刻 {session.ServerTime:F2}）");
        }
        finally
        {
            _isWaiting = false;
        }
    }

    private void OnGUI()
    {
        if (!_isWaiting)
        {
            return;
        }

        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(Screen.height * 0.04f),
            alignment = TextAnchor.MiddleCenter,
        };
        GUI.Label(new Rect(0f, 0f, Screen.width, Screen.height), _waitingText, style);
    }

    private void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"NetworkRaceStartGate: {message}", this);
        }
    }
}
