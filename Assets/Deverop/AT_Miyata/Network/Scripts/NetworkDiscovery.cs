using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

// 同じネットワーク（LAN）のサーバーを自動で探す（IPアドレスを入れなくてよいように）。
// プレイヤーのPCが「サーバーはいますか」をLAN全体へ送り（ブロードキャスト）、サーバーが「います（ゲームのポート）」と返す。
// 問い合わせた側への返事なので、WindowsのファイアウォールはプレイヤーのPCでは開けなくてよい（サーバーは問い合わせのポートを受ける）。
// 問い合わせのポートは NetworkLaunchSettings.GetDiscoveryPort()（初期値7778）。

// サーバー側：問い合わせに返事をする。NetworkSessionがサーバーを始めたときに作り、止めるときにDisposeする。
// 受信は別のスレッドで待つ（Unityの機能は使わない）。
public class NetworkDiscoveryResponder : IDisposable
{
    public const string QueryText = "MR.FindServer.1";
    public const string ReplyPrefix = "MR.Server.1 ";

    private readonly UdpClient _udp;
    private readonly ushort _gamePort;
    private readonly Thread _thread;
    private volatile bool _isDisposed;

    private NetworkDiscoveryResponder(UdpClient udp, ushort gamePort)
    {
        _udp = udp;
        _gamePort = gamePort;
        _thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "NetworkDiscoveryResponder" };
        _thread.Start();
    }

    // 問い合わせのポートを開けなければnull（サーバーは続ける。自動で探せないだけ）。
    public static NetworkDiscoveryResponder Start(ushort discoveryPort, ushort gamePort)
    {
        try
        {
            var udp = new UdpClient(new IPEndPoint(IPAddress.Any, discoveryPort));
            NetworkDiscoveryFinder.DisableConnectionReset(udp);
            Debug.Log($"NetworkDiscovery: サーバーを探す問い合わせを、ポート {discoveryPort} で受け付けます");
            return new NetworkDiscoveryResponder(udp, gamePort);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"NetworkDiscovery: 問い合わせのポート {discoveryPort} を開けませんでした（プレイヤーは自動でサーバーを見つけられません。IPアドレスを指定してください）：{exception.Message}");
            return null;
        }
    }

    public void Dispose()
    {
        _isDisposed = true;
        _udp.Close();
    }

    private void ReceiveLoop()
    {
        byte[] reply = Encoding.ASCII.GetBytes(ReplyPrefix + _gamePort);
        while (!_isDisposed)
        {
            try
            {
                var remote = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = _udp.Receive(ref remote);
                if (Encoding.ASCII.GetString(data) != QueryText)
                {
                    continue;
                }

                _udp.Send(reply, reply.Length, remote);
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                if (_isDisposed)
                {
                    return;
                }
            }
        }
    }
}

// プレイヤー側：問い合わせを送り、返事を待つ（Unityのフレームの中で、届いた返事を取り出す。別のスレッドは使わない）。
public class NetworkDiscoveryFinder : IDisposable
{
    // WindowsでUDPの送り先が無かったときに、次の受信がエラーになるのを止める設定（SIO_UDP_CONNRESET）。
    private const int SioUdpConnReset = -1744830452;

    private readonly UdpClient _udp;
    private readonly ushort _discoveryPort;
    private readonly byte[] _query = Encoding.ASCII.GetBytes(NetworkDiscoveryResponder.QueryText);

    public NetworkDiscoveryFinder(ushort discoveryPort)
    {
        _discoveryPort = discoveryPort;
        _udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        DisableConnectionReset(_udp);
    }

    public void Dispose()
    {
        _udp.Close();
    }

    // LAN全体と、このPC（サーバーが同じPCのとき）へ問い合わせる。
    public void SendQuery()
    {
        foreach (IPAddress target in GetTargets())
        {
            try
            {
                _udp.Send(_query, _query.Length, new IPEndPoint(target, _discoveryPort));
            }
            catch (SocketException)
            {
                // 送れないネットワーク（切断中など）は飛ばす。
            }
        }
    }

    // 届いた返事があれば、サーバーのアドレスとゲームのポートを返す。
    public bool TryReceive(out string address, out ushort gamePort)
    {
        address = null;
        gamePort = 0;
        try
        {
            while (_udp.Available > 0)
            {
                var remote = new IPEndPoint(IPAddress.Any, 0);
                string text = Encoding.ASCII.GetString(_udp.Receive(ref remote));
                if (!text.StartsWith(NetworkDiscoveryResponder.ReplyPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                if (ushort.TryParse(text.Substring(NetworkDiscoveryResponder.ReplyPrefix.Length), out gamePort))
                {
                    address = remote.Address.ToString();
                    return true;
                }
            }
        }
        catch (SocketException)
        {
            // 次のフレームでまた見る。
        }

        return false;
    }

    public static void DisableConnectionReset(UdpClient udp)
    {
        try
        {
            udp.Client.IOControl(SioUdpConnReset, new byte[] { 0 }, null);
        }
        catch (Exception)
        {
            // Windows以外では要らない。
        }
    }

    // 送り先：255.255.255.255、ネットワークごとのブロードキャストのアドレス（PCに有線とWi-Fiがあるとき、どちらにも届くように）、127.0.0.1。
    private static List<IPAddress> GetTargets()
    {
        var targets = new List<IPAddress> { IPAddress.Broadcast, IPAddress.Loopback };
        try
        {
            foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                foreach (UnicastIPAddressInformation unicast in networkInterface.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.IPv4Mask == null)
                    {
                        continue;
                    }

                    byte[] address = unicast.Address.GetAddressBytes();
                    byte[] mask = unicast.IPv4Mask.GetAddressBytes();
                    var broadcast = new byte[4];
                    for (int i = 0; i < 4; i++)
                    {
                        broadcast[i] = (byte)(address[i] | ~mask[i]);
                    }

                    var broadcastAddress = new IPAddress(broadcast);
                    if (!targets.Contains(broadcastAddress))
                    {
                        targets.Add(broadcastAddress);
                    }
                }
            }
        }
        catch (Exception)
        {
            // ネットワークの一覧が取れなくても、255.255.255.255 で送る。
        }

        return targets;
    }
}
