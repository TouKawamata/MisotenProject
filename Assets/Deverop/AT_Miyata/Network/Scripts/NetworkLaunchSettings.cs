using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// オンライン対戦の起動の設定（サーバーかどうか・接続先・ポート）をまとめて読む。
// 優先の順：起動オプション（NetworkCommandLine）→ 設定ファイル（ビルドだけ）→ 呼び出し側の初期値（Inspector）。
// 設定ファイル：exeと同じフォルダの network.txt。無ければ初回の起動時にひな形を作る。「キー = 値」の行、# から後は説明。
//   role          client（プレイヤーのゲーム用PC）か server（サーバー機）
//   server        サーバーのIPアドレス。auto（または空）なら、同じネットワークのサーバーを自動で探す（NetworkDiscovery）
//   port          ゲームの通信のポート
//   discoveryPort 自動で探すときの問い合わせのポート
//   opponentWait  サーバー：相手を待つ秒数（来なければ、来た人だけで始める。空いた枠はCPU）
//   mode          プレイヤーのPC：起動したときのモード。multi（サーバーにつなぐ）か single（つながない。Entryでキーを押すと切り替えられる）
//   cpu           サーバー：on（CPUと一緒に走る）か off（CPUなし。プレイヤー2人だけの1v1。相手が来るまでずっと待つ）
// エディタでは設定ファイルを読まない（Inspector・Multiplayer Play Mode のタグで決める）。
public static class NetworkLaunchSettings
{
    public const string FileName = "network.txt";
    public const string AutoAddress = "auto";
    public const ushort DefaultDiscoveryPort = 7778;

    private const string Template =
        "# オンライン対戦の設定。# から後は説明。値を書き換えたらゲームを起動し直す。\n" +
        "\n" +
        "# role：client（プレイヤーのゲーム用PC）か server（サーバー機）\n" +
        "role = client\n" +
        "\n" +
        "# mode：プレイヤーのPCの、起動したときのモード。multi（サーバーにつなぐ）か single（1人でCPUと走る）。Entry の間に M キーで切り替えられる\n" +
        "mode = multi\n" +
        "\n" +
        "# server：サーバーのIPアドレス。auto なら、同じネットワークのサーバーを自動で探す\n" +
        "server = auto\n" +
        "\n" +
        "# port：ゲームの通信のポート（サーバーとプレイヤーでそろえる）\n" +
        "port = 7777\n" +
        "\n" +
        "# discoveryPort：サーバーを自動で探すときのポート（サーバーとプレイヤーでそろえる）\n" +
        "discoveryPort = 7778\n" +
        "\n" +
        "# opponentWait：サーバーが相手を待つ秒数。この秒数たっても来なければ、来た人だけで始める（空いた枠はCPU）\n" +
        "opponentWait = 15\n" +
        "\n" +
        "# cpu：サーバーの設定。off にすると CPU なし（プレイヤー2人だけの1v1）。相手が来るまでずっと待つ（opponentWait は使わない）\n" +
        "cpu = on\n";

    private static Dictionary<string, string> _fileValues;

    // 設定ファイルの場所（exeと同じフォルダ）。エディタではnull。
    public static string FilePath => Application.isEditor ? null : Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", FileName);

    // サーバーとして起動するか（-server、または設定ファイルの role = server）。
    public static bool IsServer => NetworkCommandLine.IsServer || string.Equals(GetFileValue("role"), "server", StringComparison.OrdinalIgnoreCase);

    // 接続先。自動で探すなら AutoAddress を返す。
    public static string GetConnectAddress(string fallback)
    {
        string address = NetworkCommandLine.ConnectAddress;
        if (string.IsNullOrEmpty(address))
        {
            address = GetFileValue("server");
        }

        if (string.IsNullOrEmpty(address))
        {
            address = fallback;
        }

        return IsAuto(address) ? AutoAddress : address.Trim();
    }

    public static bool IsAuto(string address)
    {
        return string.IsNullOrWhiteSpace(address) || string.Equals(address.Trim(), AutoAddress, StringComparison.OrdinalIgnoreCase);
    }

    public static ushort GetPort(ushort fallback)
    {
        return ReadPort("-port", "port", fallback);
    }

    // 相手を待つ秒数（-opponentWait、設定ファイルの opponentWait、fallback の順）。
    public static float GetOpponentWait(float fallback)
    {
        string value = NetworkCommandLine.GetArgumentValue("-opponentWait");
        if (string.IsNullOrEmpty(value))
        {
            value = GetFileValue("opponentWait");
        }

        return float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float seconds) && seconds >= 0f ? seconds : fallback;
    }

    // CPUなし（プレイヤー2人だけの1v1）か（-noCpu、設定ファイルの cpu = off / on、fallback の順）。
    public static bool GetNoCpu(bool fallback)
    {
        if (NetworkCommandLine.HasArgument("-noCpu"))
        {
            return true;
        }

        string value = GetFileValue("cpu");
        if (string.Equals(value, "off", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(value, "on", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return fallback;
    }

    // 起動したときにシングルプレイ（サーバーにつながない）にするか（-single、設定ファイルの mode = single / multi、fallback の順）。
    public static bool GetSinglePlay(bool fallback)
    {
        if (NetworkCommandLine.HasArgument("-single"))
        {
            return true;
        }

        string value = GetFileValue("mode");
        if (string.Equals(value, "single", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(value, "multi", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return fallback;
    }

    public static ushort GetDiscoveryPort()
    {
        return ReadPort("-discoveryPort", "discoveryPort", DefaultDiscoveryPort);
    }

    private static ushort ReadPort(string argumentName, string key, ushort fallback)
    {
        if (ushort.TryParse(NetworkCommandLine.GetArgumentValue(argumentName), out ushort port))
        {
            return port;
        }

        return ushort.TryParse(GetFileValue(key), out port) ? port : fallback;
    }

    private static string GetFileValue(string key)
    {
        if (_fileValues == null)
        {
            _fileValues = LoadFile();
        }

        return _fileValues.TryGetValue(key.ToLowerInvariant(), out string value) ? value : null;
    }

    private static Dictionary<string, string> LoadFile()
    {
        var values = new Dictionary<string, string>();
        string path = FilePath;
        if (path == null)
        {
            return values;
        }

        try
        {
            if (!File.Exists(path))
            {
                File.WriteAllText(path, Template);
                Debug.Log($"NetworkLaunchSettings: 設定ファイルのひな形を作りました（{path}）");
            }

            foreach (string rawLine in File.ReadAllLines(path))
            {
                string line = rawLine;
                int commentIndex = line.IndexOf('#');
                if (commentIndex >= 0)
                {
                    line = line.Substring(0, commentIndex);
                }

                int equalIndex = line.IndexOf('=');
                if (equalIndex <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, equalIndex).Trim().ToLowerInvariant();
                string value = line.Substring(equalIndex + 1).Trim();
                values[key] = value;
            }

            Debug.Log($"NetworkLaunchSettings: 設定ファイルを読みました（{path}）：role={Show(values, "role")}、mode={Show(values, "mode")}、server={Show(values, "server")}、port={Show(values, "port")}、discoveryPort={Show(values, "discoveryport")}、opponentWait={Show(values, "opponentwait")}、cpu={Show(values, "cpu")}");
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"NetworkLaunchSettings: 設定ファイル {path} を読めませんでした（初期値で進めます）：{exception.Message}");
        }

        return values;
    }

    private static string Show(Dictionary<string, string> values, string key)
    {
        return values.TryGetValue(key, out string value) ? value : "（なし）";
    }
}
