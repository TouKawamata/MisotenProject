using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

// オンライン対戦で、2人のスタートをそろえるためのIRaceIntro。NetworkRaceRigプレハブの一部。
// オンラインのときだけ、NetworkRaceBootstrapperがRaceManagerのIntroをこれに差し替え、元のスタートの演出を Inner Intro に入れる。
// 流れ（2026-12-07）：
//   1. Entryからの画面トランジション（ScreenTransition）は、読み込みが終わっても真っ黒のまま止めておく（HoldScreen。Bootstrapperが Awake で呼ぶ）。
//   2. RaceManagerが配置の後にPlayAsyncを呼ぶ → 「準備ができた」を送り、真っ黒のまま待つ（待っている間の文字は出さない。ユーザーの希望）。
//   3. 2人そろうとサーバーがスタートの時刻を送ってくる。その時刻に画面を明けさせ、元のスタートの演出を再生する。
//   4. 演出が終わったら「演出の終わり」を送って、もう一度待つ。2人そろうとサーバーがカウントダウンの時刻を送ってくるので、
//      その時刻にPlayAsyncを終える（RaceManagerがカウントダウンを始める）。
// サーバーとの接続が切れたら、待つのをやめてそのまま進める（真っ黒のままにはしない）。
// オンラインでないとき（サーバーにつながっていない）は、元の演出をそのまま再生する。
public class NetworkRaceStartGate : MonoBehaviour, IRaceIntro
{
    [Tooltip("元のスタートの演出（IRaceIntroを実装したコンポーネント）。ふつうは空のままでよい（NetworkRaceBootstrapperが起動時にRaceManagerのIntroを入れる）。未設定なら、そろえた後すぐカウントダウンを始める")]
    [SerializeField] private MonoBehaviour _innerIntro;

    [SerializeField] private bool _showDebugLogs = true;

    private ScreenTransition _heldTransition;

    // 元のスタートの演出を入れる（NetworkRaceBootstrapperが、RaceManagerのIntroを差し替えるときに呼ぶ）。
    public void SetInnerIntro(MonoBehaviour innerIntro)
    {
        _innerIntro = innerIntro;
    }

    // Entryからの画面トランジションが明けるのを止める（オンラインのとき、Bootstrapperがゲームシーンの Awake で呼ぶ）。
    // トランジションが無い（ゲームシーンを直接再生した）ときは何もしない。
    public void HoldScreen()
    {
        if (_heldTransition != null)
        {
            return;
        }

        _heldTransition = ScreenTransition.FindBeforeReveal();
        if (_heldTransition != null)
        {
            _heldTransition.HoldReveal();
            Log("相手がそろうまで、画面を真っ黒のままにします");
        }
    }

    public async UniTask PlayAsync(CancellationToken token)
    {
        NetworkSession session = NetworkSession.Current;
        bool isOnline = session != null && session.IsJoined;
        try
        {
            if (isOnline)
            {
                await WaitForStartAsync(session, token);
            }
        }
        finally
        {
            ReleaseScreen();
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

        if (isOnline)
        {
            await WaitForCountdownAsync(session, token);
        }
    }

    private void OnDestroy()
    {
        // 待っている途中でシーンを出たときも、真っ黒のまま残さない。
        ReleaseScreen();
    }

    // 2人の配置がそろうのを待ち、サーバーが決めた時刻まで待つ。
    private async UniTask WaitForStartAsync(NetworkSession session, CancellationToken token)
    {
        session.SendReady();
        Log("準備ができたことを知らせました。相手を待ちます");

        await UniTask.WaitUntil(() => !IsAlive(session) || session.HasRaceStartTime, cancellationToken: token);
        if (!IsAlive(session))
        {
            Log("サーバーとの接続が切れたため、待つのをやめます");
            return;
        }

        await UniTask.WaitUntil(() => !IsAlive(session) || session.ServerTime >= session.RaceStartServerTime, cancellationToken: token);
        Log($"そろいました。画面を明けてスタートの演出を始めます（サーバーの時刻 {session.ServerTime:F2}）");
    }

    // 演出の終わりを知らせ、2人そろってサーバーが決めた時刻まで待つ。
    private async UniTask WaitForCountdownAsync(NetworkSession session, CancellationToken token)
    {
        if (!IsAlive(session))
        {
        return;
        }

        session.SendIntroDone();
        Log("スタートの演出が終わりました。相手を待ちます");

        await UniTask.WaitUntil(() => !IsAlive(session) || session.HasCountdownTime, cancellationToken: token);
        if (!IsAlive(session))
        {
            Log("サーバーとの接続が切れたため、待つのをやめます");
            return;
        }

        await UniTask.WaitUntil(() => !IsAlive(session) || session.ServerTime >= session.CountdownServerTime, cancellationToken: token);
        Log($"カウントダウンを始めます（サーバーの時刻 {session.ServerTime:F2}）");
    }

    private void ReleaseScreen()
    {
        if (_heldTransition == null)
        {
            return;
        }

        _heldTransition.ReleaseReveal();
        _heldTransition = null;
    }

    private static bool IsAlive(NetworkSession session)
    {
        return NetworkSession.Current == session && session.IsRunning;
    }

    private void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"NetworkRaceStartGate: {message}", this);
        }
    }
}
