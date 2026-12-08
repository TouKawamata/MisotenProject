using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace AT_Murayama.TestFlight.Editor
{
    // チュートリアルのUI専用の日本語フォントアセット（TMP）を作る・取ってくる。
    //
    // 理由：共有のフォントアセット（TeamResources/Art/Fonts/NotoSerifJP-Bold SDF.asset）は、使った文字をその場で足す方式（Dynamic）だが、
    // 1024x1024 の1枚だけ（Multi Atlas Textures が OFF）で、サンプリングサイズ 90 のため、約100文字で一杯になる。
    // チュートリアルの説明文は漢字が多く、それだけで一杯になり、ポーズメニューなど他のUIの文字が □ になった（2026-12-04 確認）。
    // そこで、チュートリアルのUIは、同じ元のフォント（.ttf。参照するだけで変えない）から作った専用のアセットを使う。
    // 専用のアセットは Multi Atlas Textures を ON にして、一杯になったら2枚目以降を足す（文字が □ にならない）。
    public static class TutorialFontAssetUtility
    {
        public const string SourceFontPath = "Assets/TeamResources/Art/Fonts/NotoSerifJP-Bold.ttf";
        public const string TutorialFontPath = "Assets/Deverop/AT_Murayama/TestFlight/Fonts/TF_NotoSerifJP-Bold SDF.asset";

        // 共有のフォントアセットと同じ見た目にする（サンプリングサイズ・余白・描き方）。
        private const int SamplingPointSize = 90;
        private const int AtlasPadding = 9;
        private const int AtlasSize = 1024;

        // 専用のフォントアセットを返す。無ければ作る（作れなければ null）。created：今作ったか。
        public static TMP_FontAsset GetOrCreate(out bool created, out string error)
        {
            created = false;
            error = null;

            TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TutorialFontPath);
            if (existing != null)
            {
                return existing;
            }

            Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(SourceFontPath);
            if (sourceFont == null)
            {
                error = $"元のフォントが見つかりません：{SourceFontPath}";
                return null;
            }

            if (!EnsureFolder("Assets/Deverop/AT_Murayama/TestFlight", "Fonts"))
            {
                error = "フォルダを作れませんでした：Assets/Deverop/AT_Murayama/TestFlight/Fonts";
                return null;
            }

            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(sourceFont, SamplingPointSize, AtlasPadding, GlyphRenderMode.SDFAA, AtlasSize, AtlasSize,
                AtlasPopulationMode.Dynamic, true);
            if (fontAsset == null)
            {
                error = "フォントアセットを作れませんでした（元のフォントの Include Font Data が OFF の可能性）";
                return null;
            }

            fontAsset.name = "TF_NotoSerifJP-Bold SDF";

            // 共有のフォントアセットと同じシェーダーにする（作った直後はモバイル用のシェーダー）。
            Shader distanceField = Shader.Find("TextMeshPro/Distance Field");
            if (distanceField != null)
            {
                fontAsset.material.shader = distanceField;
            }

            AssetDatabase.CreateAsset(fontAsset, TutorialFontPath);

            // 文字を描く画像（アトラス）とマテリアルは、アセットの中に入れておかないと保存されない。
            Texture2D atlas = fontAsset.atlasTextures[0];
            atlas.name = fontAsset.name + " Atlas";
            AssetDatabase.AddObjectToAsset(atlas, fontAsset);

            Material material = fontAsset.material;
            material.name = atlas.name + " Material";
            AssetDatabase.AddObjectToAsset(material, fontAsset);

            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(TutorialFontPath);

            created = true;
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TutorialFontPath);
        }

        private static bool EnsureFolder(string parent, string name)
        {
            string path = parent + "/" + name;
            if (AssetDatabase.IsValidFolder(path))
            {
                return true;
            }

            return !string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, name));
        }
    }
}
