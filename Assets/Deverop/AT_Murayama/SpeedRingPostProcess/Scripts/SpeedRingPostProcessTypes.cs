using System;
using UnityEngine;

namespace AT_Murayama.SpeedRingPostProcess
{
    /// <summary>
    /// ストリークのスクロール方向。
    /// </summary>
    public enum SpeedRingFlowDirection
    {
        [InspectorName("下 → 上（加速・上昇）")]
        Upward = 1,

        [InspectorName("上 → 下（減速・下降）")]
        Downward = -1
    }

    /// <summary>
    /// 加速リングと減速リングが連続・重複した際の優先ルール。
    /// </summary>
    public enum SpeedRingConflictPolicy
    {
        [InspectorName("後勝ち（最後に通ったリングへ即切替・推奨）")]
        LatestWins = 0,

        [InspectorName("減速優先（ブーストロック仕様に合わせる）")]
        SlowDownPriority = 1,

        [InspectorName("加速優先")]
        SpeedUpPriority = 2
    }

    /// <summary>
    /// ワンクリックで切り替えられるカラーパレットプリセット。
    /// 適用後もインスペクターの Color フィールドで自由に微調整可能。
    /// </summary>
    public enum SpeedRingColorPreset
    {
        [InspectorName("リング色同期（加速:ミント緑 / 減速:コーラルレッド）")]
        RingSynced_GreenRed = 0,

        [InspectorName("プラズマ対比（加速:シアン / 減速:クリアバイオレット）")]
        Plasma_CyanViolet = 1,

        [InspectorName("サイバーレース（加速:エメラルド / 減速:ネオンローズ）")]
        Cyber_EmeraldCrimson = 2,

        [InspectorName("クール対比（加速:スカイブルー / 減速:ディープインディゴ）")]
        HighContrast_BlueAmberRed = 3
    }

    /// <summary>
    /// 色だけをまとめたもの。リング以外の演出（妨害弾など）が、リングと同じ見た目を別の色で出すときに使う。
    /// </summary>
    [Serializable]
    public struct SpeedRingColorSet
    {
        [Tooltip("外周ビネットの色（Alphaはビネットの濃さ）")]
        [ColorUsage(true, false)]
        public Color vignetteColor;

        [Tooltip("ストリーク（縦に流れる線）のメイン色")]
        [ColorUsage(false, true)]
        public Color patternColor;

        [Tooltip("ストリークの先端・粒子の色")]
        [ColorUsage(false, true)]
        public Color accentColor;
    }

    /// <summary>
    /// 案A（スタンダード・ストリーム）用のビジュアル調整パラメータ。
    /// 加速用・減速用それぞれで色・ビネット・ストリーク・通過インパクトを独立調整可能。
    /// </summary>
    [Serializable]
    public struct SpeedRingVisualConfig
    {
        [Header("カラー設定（自由に変更可能）")]
        [Tooltip("外周ビネットの基本色（Alpha はビネット自体の濃さ）")]
        [ColorUsage(true, false)]
        public Color vignetteColor;

        [Tooltip("ストリークのメイン発光色（HDR対応）")]
        [ColorUsage(false, true)]
        public Color patternColor;

        [Tooltip("ストリーク先端・粒子のハイライト色（HDR対応）")]
        [ColorUsage(false, true)]
        public Color accentColor;

        [Header("ビネット設定")]
        [Range(0f, 1.5f)] public float vignetteIntensity;
        [Tooltip("画面中央をクリアに保つ半径（大きいほど中央視界が広い）")]
        [Range(0.10f, 0.95f)] public float centerClearRadius;
        [Range(0.05f, 1.00f)] public float edgeSoftness;
        [Tooltip("明るい昼空でもビネット・ストリークをくっきり見せる外周の引き締め暗化")]
        [Range(0f, 1f)] public float darkenEdge;

        [Header("ストリーク・フロー設定（案A）")]
        [Range(0f, 2.0f)] public float patternIntensity;
        [Range(0.1f, 6.0f)] public float scrollSpeed;
        public SpeedRingFlowDirection flowDirection;
        [Tooltip("ストリークの細かさ・本数密度")]
        [Range(0.3f, 3.0f)] public float patternScale;
        [Tooltip("画面左右端からストリークを表示する幅の割合（0.19 = 左右それぞれ端19%）")]
        [Range(0.05f, 0.50f)] public float sideWidth;

        [Header("通過インパクト・質感")]
        [Tooltip("リング通過直後（0〜0.18秒）のエッジフラッシュ強度")]
        [Range(0f, 1.5f)] public float impactFlashIntensity;
        [Tooltip("減速時のみ有効：外周の彩度を落としてデバフ感を補う")]
        [Range(0f, 1f)] public float peripheralDesaturation;
        [Tooltip("加速時のみ有効：微細なコントラスト＆鮮やかさ強調")]
        [Range(0f, 0.5f)] public float contrastBoost;

        public static void GetPalette(
            SpeedRingColorPreset preset,
            bool isDecel,
            out Color vignette,
            out Color patternCol,
            out Color accentCol)
        {
            switch (preset)
            {
                case SpeedRingColorPreset.Plasma_CyanViolet:
                    if (!isDecel)
                    {
                        vignette   = new Color(0.14f, 0.84f, 1.00f, 0.36f);
                        patternCol = new Color(0.24f, 1.12f, 1.32f, 1.00f);
                        accentCol  = new Color(0.82f, 1.35f, 1.48f, 1.00f);
                    }
                    else
                    {
                        vignette   = new Color(0.56f, 0.30f, 0.96f, 0.38f);
                        patternCol = new Color(0.82f, 0.42f, 1.28f, 1.00f);
                        accentCol  = new Color(1.12f, 0.72f, 1.42f, 1.00f);
                    }
                    break;

                case SpeedRingColorPreset.Cyber_EmeraldCrimson:
                    if (!isDecel)
                    {
                        vignette   = new Color(0.10f, 0.92f, 0.76f, 0.36f);
                        patternCol = new Color(0.20f, 1.18f, 0.98f, 1.00f);
                        accentCol  = new Color(0.80f, 1.38f, 1.32f, 1.00f);
                    }
                    else
                    {
                        vignette   = new Color(0.92f, 0.22f, 0.56f, 0.36f);
                        patternCol = new Color(1.20f, 0.32f, 0.68f, 1.00f);
                        accentCol  = new Color(1.38f, 0.65f, 0.88f, 1.00f);
                    }
                    break;

                case SpeedRingColorPreset.HighContrast_BlueAmberRed:
                    if (!isDecel)
                    {
                        vignette   = new Color(0.16f, 0.70f, 1.00f, 0.36f);
                        patternCol = new Color(0.30f, 1.08f, 1.38f, 1.00f);
                        accentCol  = new Color(0.88f, 1.35f, 1.50f, 1.00f);
                    }
                    else
                    {
                        vignette   = new Color(0.28f, 0.38f, 0.88f, 0.40f);
                        patternCol = new Color(0.45f, 0.62f, 1.24f, 1.00f);
                        accentCol  = new Color(0.78f, 0.92f, 1.42f, 1.00f);
                    }
                    break;

                case SpeedRingColorPreset.RingSynced_GreenRed:
                default:
                    if (!isDecel)
                    {
                        vignette   = new Color(0.12f, 0.94f, 0.45f, 0.36f);
                        patternCol = new Color(0.22f, 1.18f, 0.62f, 1.00f);
                        accentCol  = new Color(0.82f, 1.38f, 1.10f, 1.00f);
                    }
                    else
                    {
                        vignette   = new Color(0.94f, 0.24f, 0.36f, 0.38f);
                        patternCol = new Color(1.18f, 0.34f, 0.44f, 1.00f);
                        accentCol  = new Color(1.38f, 0.68f, 0.62f, 1.00f);
                    }
                    break;
            }
        }

        public static SpeedRingVisualConfig CreateDefaultAccel(
            SpeedRingColorPreset colorPreset = SpeedRingColorPreset.RingSynced_GreenRed)
        {
            GetPalette(colorPreset, false, out Color vig, out Color pat, out Color acc);

            return new SpeedRingVisualConfig
            {
                vignetteColor = vig,
                patternColor = pat,
                accentColor = acc,
                vignetteIntensity = 0.45f,
                centerClearRadius = 0.64f,
                edgeSoftness = 0.48f,
                darkenEdge = 0.08f,
                patternIntensity = 0.58f,
                scrollSpeed = 1.65f,
                flowDirection = SpeedRingFlowDirection.Upward,
                patternScale = 1.00f,
                sideWidth = 0.19f,
                impactFlashIntensity = 0.50f,
                peripheralDesaturation = 0.0f,
                contrastBoost = 0.12f
            };
        }

        public static SpeedRingVisualConfig CreateDefaultDecel(
            SpeedRingColorPreset colorPreset = SpeedRingColorPreset.RingSynced_GreenRed)
        {
            GetPalette(colorPreset, true, out Color vig, out Color pat, out Color acc);

            return new SpeedRingVisualConfig
            {
                vignetteColor = vig,
                patternColor = pat,
                accentColor = acc,
                vignetteIntensity = 0.50f,
                centerClearRadius = 0.62f,
                edgeSoftness = 0.50f,
                darkenEdge = 0.12f,
                patternIntensity = 0.55f,
                scrollSpeed = 1.05f,
                flowDirection = SpeedRingFlowDirection.Downward,
                patternScale = 1.00f,
                sideWidth = 0.19f,
                impactFlashIntensity = 0.42f,
                peripheralDesaturation = 0.10f,
                contrastBoost = 0.0f
            };
        }
    }
}
