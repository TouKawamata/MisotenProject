// サーバーが確定したゴールの記録（1人分）。
public struct NetworkRaceResultEntry
{
    public int Slot;

    // GOからの秒数（ゴールした本人のPCで測った値）。
    public float FinishTime;
}
