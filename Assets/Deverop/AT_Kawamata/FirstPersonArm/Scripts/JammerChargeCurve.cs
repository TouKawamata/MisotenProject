using UnityEngine;

// 溜め弾の大きさ（本弾を1とした比）の計算。小刻みに大小しながら全体は大きくなり、溜め終わりでちょうど1（本弾と同じ大きさ）になる。
public static class JammerChargeCurve
{
    // 進みがここを過ぎたら、小刻みな揺れを弱めていき、1で無くす。
    private const float PulseFadeStart = 0.85f;

    // progress：溜めの進み（0～1）、elapsed：溜め始めてからの秒数（揺れに使う）、startRatio：溜め始めの大きさ、
    // growthPower：大きくなり方（1で一定、大きいほど最後に一気に大きくなる）、pulseAmplitude：揺れ幅（今の大きさに対する割合）、pulseFrequency：揺れの回数（回/秒）。
    public static float Evaluate(float progress, float elapsed, float startRatio, float growthPower, float pulseAmplitude, float pulseFrequency)
    {
        progress = Mathf.Clamp01(progress);
        float growth = Mathf.Lerp(startRatio, 1f, Mathf.Pow(progress, growthPower));
        float pulseWeight = 1f - Mathf.InverseLerp(PulseFadeStart, 1f, progress);
        float pulse = 1f + pulseAmplitude * pulseWeight * Mathf.Sin(elapsed * pulseFrequency * Mathf.PI * 2f);
        return Mathf.Max(0f, growth * pulse);
    }
}
