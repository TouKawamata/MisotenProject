using System;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

// ビルドを起動した直後（タイトルより前）に、Windowsのファイアウォールの「アクセスを許可しますか」を出す。
// 何もしないとEntryでサーバーを探し始めたとき（NetworkDiscovery）まで出ないため、起動した直後に受信の待ち受けを開いておく。
// UDPのソケットは開くだけではダイアログが出なかったため、TCPの待ち受け（すべてのアドレス・空いているポート）を使う。Windowsは待ち受けを始めたときに聞いてくる。
// 接続は受け付けない（Acceptしない）。ダイアログが出る前に閉じないように、ゲームが終わるときまで開いたままにする。
// 許可はexeごとなので、ゲームの通信（UDP 7777・7778）もこれで通る。一度許可すれば次からは出ない。
// エディタでは何もしない（許可を聞かれるのはUnityのexeのため）。
public static class NetworkFirewallPrompt
{
    private static TcpListener _listener;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Open()
    {
        if (Application.isEditor || _listener != null)
        {
            return;
        }

        try
        {
            _listener = new TcpListener(IPAddress.Any, 0);
            _listener.Start(1);
            Application.quitting += Close;
        }
        catch (Exception e)
        {
            _listener = null;
            Debug.LogWarning($"NetworkFirewallPrompt: ファイアウォールの許可を出すための待ち受けを開けませんでした（{e.Message}）。Entryでサーバーを探すときに出ます");
        }
    }

    private static void Close()
    {
        Application.quitting -= Close;
        if (_listener == null)
        {
            return;
        }

        _listener.Stop();
        _listener = null;
    }
}
