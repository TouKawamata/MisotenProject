using NUnit.Framework;

// 溜め弾の大きさの計算（JammerChargeCurve）のテスト。Test RunnerのEditModeで実行する。
public class JammerChargeCurveTest
{
    private const float StartRatio = 0.1f;
    private const float GrowthPower = 2.5f;
    private const float PulseAmplitude = 0.15f;
    private const float PulseFrequency = 12f;

    [Test]
    public void 溜め始めは最初の大きさになる()
    {
        Assert.AreEqual(StartRatio, Evaluate(0f, 0f), 0.0001f);
    }

    // 揺れの途中のどの瞬間に溜め終わっても、本弾と同じ大きさになる（差し替えたときに大きさが飛ばない）。
    [Test]
    public void 溜め終わりは必ず本弾と同じ大きさになる()
    {
        for (float elapsed = 0f; elapsed < 1f; elapsed += 0.013f)
        {
            Assert.AreEqual(1f, Evaluate(1f, elapsed), 0.0001f, $"elapsed={elapsed}");
        }
    }

    [Test]
    public void 揺れが無ければ大きくなり続ける()
    {
        float previous = 0f;
        for (int i = 0; i <= 100; i++)
        {
            float ratio = JammerChargeCurve.Evaluate(i / 100f, i * 0.0083f, StartRatio, GrowthPower, 0f, PulseFrequency);
            Assert.Greater(ratio, previous, $"progress={i / 100f}");
            previous = ratio;
        }
    }

    [Test]
    public void 途中は小刻みに大小する()
    {
        float quarterCycle = 0.25f / PulseFrequency;
        float middle = Evaluate(0.5f, 0f);
        Assert.Greater(Evaluate(0.5f, quarterCycle), middle);
        Assert.Less(Evaluate(0.5f, quarterCycle * 3f), middle);
    }

    [Test]
    public void 揺れ幅が大きすぎても負にならない()
    {
        for (float elapsed = 0f; elapsed < 1f; elapsed += 0.013f)
        {
            Assert.GreaterOrEqual(JammerChargeCurve.Evaluate(0.5f, elapsed, StartRatio, GrowthPower, 3f, PulseFrequency), 0f);
        }
    }

    [Test]
    public void 範囲外の進みは端に収める()
    {
        Assert.AreEqual(Evaluate(0f, 0f), Evaluate(-1f, 0f), 0.0001f);
        Assert.AreEqual(1f, Evaluate(2f, 0.3f), 0.0001f);
    }

    private static float Evaluate(float progress, float elapsed)
    {
        return JammerChargeCurve.Evaluate(progress, elapsed, StartRatio, GrowthPower, PulseAmplitude, PulseFrequency);
    }
}
