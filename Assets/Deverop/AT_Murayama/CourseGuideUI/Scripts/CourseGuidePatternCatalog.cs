using UnityEngine;

namespace AT_Murayama.CourseGuideUI
{
    /// <summary>
    /// 組み込みビジュアルパターンのメタ情報カタログ。
    /// 将来新しいシェーダーパターンを正式追加する場合は、CourseGuidePatternType に項目を追加し、
    /// ここへ 1 エントリ追加するだけで全 UI・エディタ切替に自動反映される。
    /// </summary>
    public static class CourseGuidePatternCatalog
    {
        public struct PatternDescriptor
        {
            public CourseGuidePatternType Type;
            public string ShortLabel;
            public string DisplayName;
            public string Description;
            public string ShaderName;
            public CourseGuidePatternLayout Layout;
            public Vector2 RecommendedSize;
        }

        public static readonly PatternDescriptor[] BuiltInPatterns = new PatternDescriptor[]
        {
            new PatternDescriptor
            {
                Type = CourseGuidePatternType.VisorArc,
                ShortLabel = "01 VisorArc",
                DisplayName = "01. バイザー軌道アーク＆収束ブラケット",
                Description = "HelmetHUDと同系統の分割同心円弧・目盛り・収束ブラケット[ ]・光パルス。橋の下時は上側に警告天井ハッチング帯を表示。",
                ShaderName = "AT_Murayama/CourseGuideUI/01_VisorArc",
                Layout = CourseGuidePatternLayout.AnchoredBox,
                RecommendedSize = new Vector2(360f, 360f)
            },
            new PatternDescriptor
            {
                Type = CourseGuidePatternType.FlightGate,
                ShortLabel = "02 FlightGate",
                DisplayName = "02. フライトディレクター枠＆ピッチラダー",
                Description = "戦闘機HUD風の誘導ターゲット枠が目標方向へ収束。橋の下時は破線の下降ピッチラダーが流れ落ちる。",
                ShaderName = "AT_Murayama/CourseGuideUI/02_FlightGate",
                Layout = CourseGuidePatternLayout.AnchoredBox,
                RecommendedSize = new Vector2(380f, 340f)
            },
            new PatternDescriptor
            {
                Type = CourseGuidePatternType.EdgeSweep,
                ShortLabel = "03 EdgeSweep",
                DisplayName = "03. 周辺視野エッジ光スイープ",
                Description = "画面四辺に沿った発光セグメント帯が進行方向へ脈動・スキャン点灯。中央視界を完全に開放する周辺視野ガイド。",
                ShaderName = "AT_Murayama/CourseGuideUI/03_EdgeSweep",
                Layout = CourseGuidePatternLayout.FullScreenEdge,
                RecommendedSize = new Vector2(1920f, 1080f)
            },
            new PatternDescriptor
            {
                Type = CourseGuidePatternType.HoloGlyph,
                ShortLabel = "04 HoloGlyph",
                DisplayName = "04. ホログラフィック状況グリフ",
                Description = "矢印を使わず、Y字分岐フォーク・橋アーチ潜り軌跡・バンク傾きウィングバーの幾何学ネオン線画＋流れる光点で直感伝達。",
                ShaderName = "AT_Murayama/CourseGuideUI/04_HoloGlyph",
                Layout = CourseGuidePatternLayout.AnchoredBox,
                RecommendedSize = new Vector2(360f, 360f)
            },
            new PatternDescriptor
            {
                Type = CourseGuidePatternType.CyberChevron,
                ShortLabel = "05 CyberChevron",
                DisplayName = "05. 多層サイバー・シェブロン波",
                Description = "デジタルスリット入りの鋭角Vシェブロン4連波＋二重細線ガイド枠＋中心レーザーレール。進行方向へ加速ウェーブ発光するSFポインター。",
                ShaderName = "AT_Murayama/CourseGuideUI/05_CyberChevron",
                Layout = CourseGuidePatternLayout.AnchoredBox,
                RecommendedSize = new Vector2(360f, 340f)
            },
            new PatternDescriptor
            {
                Type = CourseGuidePatternType.PrismSpear,
                ShortLabel = "06 PrismSpear",
                DisplayName = "06. ホログラム・プリズムスピア",
                Description = "中抜き幾何学クリスタル矛先（二重ひし形スピアヘッド）＋前方へ弾け飛ぶ2段ゴースト残像＋背景ジャイロリング。",
                ShaderName = "AT_Murayama/CourseGuideUI/06_PrismSpear",
                Layout = CourseGuidePatternLayout.AnchoredBox,
                RecommendedSize = new Vector2(360f, 340f)
            },
            new PatternDescriptor
            {
                Type = CourseGuidePatternType.PulseRibbon,
                ShortLabel = "07 PulseRibbon",
                DisplayName = "07. キネティックLEDフェザー・アロー",
                Description = "矢羽根状に並ぶ6段のLEDスラット列が後方から先端へ超高速シーケンシャル点灯。0.1秒で視線を誘導する近未来ウィンカー型ポインター。",
                ShaderName = "AT_Murayama/CourseGuideUI/07_PulseRibbon",
                Layout = CourseGuidePatternLayout.AnchoredBox,
                RecommendedSize = new Vector2(360f, 340f)
            },
            new PatternDescriptor
            {
                Type = CourseGuidePatternType.OrbitalPointer,
                ShortLabel = "08 OrbitalPointer",
                DisplayName = "08. オービタル・コンパス指針",
                Description = "HelmetHUD準拠の二重逆回転ジャイロリング外周に、鋭利な中抜きキャレット指針＋射出パルスがロックオンする方向コンパス。",
                ShaderName = "AT_Murayama/CourseGuideUI/08_OrbitalPointer",
                Layout = CourseGuidePatternLayout.AnchoredBox,
                RecommendedSize = new Vector2(360f, 360f)
            }
        };

        public static bool TryGetBuiltIn(CourseGuidePatternType type, out PatternDescriptor descriptor)
        {
            for (int i = 0; i < BuiltInPatterns.Length; i++)
            {
                if (BuiltInPatterns[i].Type == type)
                {
                    descriptor = BuiltInPatterns[i];
                    return true;
                }
            }

            descriptor = default;
            return false;
        }

        public static Shader ResolveShader(CourseGuidePatternType type, Shader customShader)
        {
            if (type == CourseGuidePatternType.CustomShader)
            {
                return customShader;
            }

            if (TryGetBuiltIn(type, out PatternDescriptor descriptor))
            {
                return Shader.Find(descriptor.ShaderName);
            }

            return null;
        }

        public static CourseGuidePatternLayout ResolveLayout(
            CourseGuidePatternType type,
            CourseGuidePatternLayout customShaderLayout,
            ICourseGuideVisual customVisual)
        {
            if (type == CourseGuidePatternType.CustomShader)
            {
                return customShaderLayout;
            }

            if (type == CourseGuidePatternType.CustomVisual && customVisual != null)
            {
                return customVisual.PreferredLayout;
            }

            if (TryGetBuiltIn(type, out PatternDescriptor descriptor))
            {
                return descriptor.Layout;
            }

            return CourseGuidePatternLayout.AnchoredBox;
        }
    }
}
