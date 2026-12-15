using System;

// オンライン対戦の起動オプション（ビルドしたexeで使う）を読む。NetworkConnector・NetworkLobbyで共通。
//   -server            サーバーとして起動する（-batchmode -nographics と合わせると、画面を出さずに動く）
//   -connect <IP>      そのサーバーへ参加する
//   -port <番号>       ポート番号
//   -discoveryPort <番号>  サーバーを自動で探すときのポート（初期値7778）
//   -opponentWait <秒>     サーバー：相手を待つ秒数
//   -noCpu             サーバー：CPUなし（プレイヤー2人だけの1v1）
//   -single            プレイヤーのPC：シングルプレイ（サーバーにつながない）で起動する
// 設定ファイル（network.txt）と合わせた値は NetworkLaunchSettings で読む（こちらが優先）。
public static class NetworkCommandLine
{
    public static bool IsServer => HasArgument("-server");

    // -connect の値。無ければnull。
    public static string ConnectAddress => GetArgumentValue("-connect");

    public static ushort ReadPort(ushort defaultPort)
    {
        string value = GetArgumentValue("-port");
        return ushort.TryParse(value, out ushort port) ? port : defaultPort;
    }

    public static bool HasArgument(string name)
    {
        return Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;
    }

    public static string GetArgumentValue(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
