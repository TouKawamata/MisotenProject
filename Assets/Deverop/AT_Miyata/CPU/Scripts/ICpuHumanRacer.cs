// CPUから見て「人が操作しているレーサー」かを教える窓口（IsPlayerのPlayer以外）。
// オンライン対戦のサーバーにはPlayerがおらず、2人のプレイヤーは代役（RemoteRacer）になるので、追い上げ補正の基準を見つけるのに使う。
public interface ICpuHumanRacer
{
    bool IsHumanRacer { get; }
}
