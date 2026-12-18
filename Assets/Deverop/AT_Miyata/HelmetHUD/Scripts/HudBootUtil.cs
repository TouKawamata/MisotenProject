using System.Text;
using UnityEngine;

/// <summary>
/// 起動アニメ（HelmetHudBoot・HudPartBoot）で使う小物。
/// </summary>
public static class HudBootUtil
{
    private const string ScrambleCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789#%&*/<>";

    /// <summary>電源が入るように、2回ほど点いたり消えたりしてから点きっぱなしになる（0 より前は消えている）</summary>
    public static float FlickerIn(float rate)
    {
        if (rate <= 0f)
        {
            return 0f;
        }
        if (rate >= 0.6f)
        {
            return 1f;
        }
        if (rate < 0.12f)
        {
            return 0.8f;
        }
        if (rate < 0.25f)
        {
            return 0.1f;
        }
        if (rate < 0.4f)
        {
            return 1f;
        }
        return 0.35f;
    }

    public static float EaseOutCubic(float rate)
    {
        float remain = 1f - Mathf.Clamp01(rate);
        return 1f - remain * remain * remain;
    }

    /// <summary>0～1 のでたらめな数（同じ番号・同じ seed なら同じ値）</summary>
    public static float Hash(int n, float seed)
    {
        float value = Mathf.Sin((n + seed * 7.13f) * 12.9898f) * 43758.5453f;
        return value - Mathf.Floor(value);
    }

    /// <summary>
    /// 1文字ずつ、でたらめな文字から決まっていく文字（TextMeshPro のリッチテキスト）を作る。
    /// まだ出ていない文字は透明にして位置だけ取っておく（真ん中ぞろえで文字が動かないように）。
    /// </summary>
    /// <param name="local">文字が出始めてからの秒数</param>
    /// <param name="scrambleStep">でたらめな文字を変える番号（時間で増やす）</param>
    public static void BuildScrambledText(StringBuilder builder, string text, float local, float charInterval, float scrambleDuration, int scrambleStep, float seed)
    {
        builder.Clear();
        if (local < 0f)
        {
            return;
        }

        builder.Append("<mspace=0.7em>");
        bool hiding = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            float charLocal = local - i * charInterval;
            if (charLocal < 0f && !hiding)
            {
                builder.Append("<alpha=#00>");
                hiding = true;
            }
            if (!hiding && charLocal < scrambleDuration && !char.IsWhiteSpace(c))
            {
                int index = Mathf.FloorToInt(Hash(scrambleStep * 31 + i, seed) * ScrambleCharacters.Length) % ScrambleCharacters.Length;
                c = ScrambleCharacters[index];
            }
            builder.Append(c);
        }
    }
}
