using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 妨害弾のUI（残弾・警告）に使うアイコンの画像を、弾のエフェクト（jammerEffect）を撮影して作り直す。エフェクトの見た目を変えたら、メニューから実行する。
// 黒と白の背景で1回ずつ撮り、その差から透明度を求める（光を足すだけのエフェクトは差が出ないので、明るさも透明度にする）。
public static class JammerIconBaker
{
    private const string EffectPath = "Assets/Deverop/AT_Kawamata/Effect/jammerEffect.prefab";
    private const string IconPath = "Assets/Deverop/AT_Kawamata/UI/Textures/JammerIcon.png";

    // 使った弾に出す、灰色のアイコン。
    private const string GrayIconPath = "Assets/Deverop/AT_Kawamata/UI/Textures/JammerIconGray.png";

    // 画像の大きさ（px）と、エフェクトの周りに空ける余白の割合。
    private const int Size = 256;
    private const float Padding = 0.16f;

    // エフェクトを何秒進めた見た目を撮るか。
    private const float SimulateTime = 1f;

    // 撮るときの明るさ。下げると、明るいところの色味が残る。
    private const float Exposure = 1f;

    // 中が透けて背景に埋もれないよう、後ろに敷く丸の色と大きさ（エフェクトの半径に対する割合）。
    private static readonly Color BackColor = new Color(0.02f, 0.04f, 0.25f, 0.8f);
    private const float BackRadius = 0.95f;

    // 透明度がこれより小さいところは、エフェクトの外とみなす。
    private const float EdgeAlpha = 0.03f;

    [MenuItem("Tools/Jammer/アイコン画像を作り直す")]
    public static void Bake()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath);
        if (prefab == null)
        {
            Debug.LogError($"JammerIconBaker: エフェクトが見つかりません（{EffectPath}）");
            return;
        }

        var scene = EditorSceneManager.NewPreviewScene();
        List<ScriptableRendererFeature> disabledFeatures = DisableRendererFeatures();
        try
        {
            var effect = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            effect.transform.position = Vector3.zero;
            var particles = effect.GetComponentsInChildren<ParticleSystem>();
            foreach (ParticleSystem particle in particles)
            {
                particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                particle.useAutoRandomSeed = false;
                particle.randomSeed = 1;
                particle.Simulate(SimulateTime, false, true);
            }

            Camera camera = CreateCamera(scene);

            // 大きめに撮って、エフェクトの映っている範囲を調べてから、ちょうど収まる大きさで撮り直す。
            camera.orthographicSize = 8f;
            camera.orthographicSize = Mathf.Max(0.1f, GetContentRadius(Capture(camera)) * camera.orthographicSize * (1f + Padding));

            Color[] pixels = Capture(camera);
            AddBack(pixels);
            Save(IconPath, pixels);
            Save(GrayIconPath, ToGray(pixels));
        }
        finally
        {
            foreach (ScriptableRendererFeature feature in disabledFeatures)
            {
                feature.SetActive(true);
            }

            EditorSceneManager.ClosePreviewScene(scene);
        }

        ImportAsSprite(IconPath);
        ImportAsSprite(GrayIconPath);
        Debug.Log($"JammerIconBaker: アイコン画像を作りました（{IconPath}）");
    }

    private static void AddBack(Color[] pixels)
    {
        float radius = Size * 0.5f / (1f + Padding) * BackRadius;
        for (int i = 0; i < pixels.Length; i++)
        {
            var offset = new Vector2(i % Size + 0.5f - Size * 0.5f, i / Size + 0.5f - Size * 0.5f);
            float backAlpha = BackColor.a * Mathf.Clamp01(radius - offset.magnitude + 0.5f);
            Color front = pixels[i];
            float alpha = front.a + backAlpha * (1f - front.a);
            if (alpha > 0f)
            {
                Color color = (front * front.a + BackColor * (backAlpha * (1f - front.a))) / alpha;
                pixels[i] = new Color(color.r, color.g, color.b, alpha);
            }
        }
    }

    private static Color[] ToGray(Color[] pixels)
    {
        var gray = new Color[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            // 青は明るさとしては暗く出るので、一番明るい成分も混ぜて模様を残す。
            float value = Mathf.Lerp(pixels[i].grayscale, pixels[i].maxColorComponent, 0.4f) * 0.75f;
            gray[i] = new Color(value, value, value, pixels[i].a);
        }

        return gray;
    }

    private static void Save(string path, Color[] pixels)
    {
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        texture.SetPixels(pixels);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
    }

    private static void ImportAsSprite(string path)
    {
        AssetDatabase.ImportAsset(path);
        if (AssetImporter.GetAtPath(path) is TextureImporter importer && importer.textureType != TextureImporterType.Sprite)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }
    }

    private static Camera CreateCamera(UnityEngine.SceneManagement.Scene scene)
    {
        var cameraObject = new GameObject("JammerIconCamera");
        EditorSceneManager.MoveGameObjectToScene(cameraObject, scene);
        cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 0f, -20f), Quaternion.identity);

        var camera = cameraObject.AddComponent<Camera>();
        camera.scene = scene;
        camera.orthographic = true;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 100f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.allowHDR = true;
        camera.enabled = false;

        var data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = false;
        data.renderShadows = false;
        return camera;
    }

    // 画面全体にかかるノイズ・雲などが写り込まないよう、撮る間だけ止める（アセットには保存しない）。
    private static List<ScriptableRendererFeature> DisableRendererFeatures()
    {
        var disabled = new List<ScriptableRendererFeature>();
        if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline)
        {
            return disabled;
        }

        foreach (ScriptableRendererData rendererData in pipeline.rendererDataList)
        {
            if (rendererData == null)
            {
                continue;
            }

            foreach (ScriptableRendererFeature feature in rendererData.rendererFeatures)
            {
                if (feature != null && feature.isActive)
                {
                    feature.SetActive(false);
                    disabled.Add(feature);
                }
            }
        }

        return disabled;
    }

    private static Color[] Capture(Camera camera)
    {
        Color[] onBlack = Render(camera, Color.black);
        Color[] onWhite = Render(camera, Color.white);
        var pixels = new Color[onBlack.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            Color black = onBlack[i];
            Color white = onWhite[i];
            float covered = 1f - Mathf.Clamp01(((white.r - black.r) + (white.g - black.g) + (white.b - black.b)) / 3f);

            // 1を超える明るい色は、画面で見たときと同じく白に寄せながら1以下に収める。
            var color = new Color(Compress(black.r), Compress(black.g), Compress(black.b));
            float alpha = Mathf.Max(covered, color.maxColorComponent);
            if (alpha <= 0.001f)
            {
                pixels[i] = Color.clear;
                continue;
            }

            pixels[i] = new Color(
                Mathf.LinearToGammaSpace(Mathf.Clamp01(color.r / alpha)),
                Mathf.LinearToGammaSpace(Mathf.Clamp01(color.g / alpha)),
                Mathf.LinearToGammaSpace(Mathf.Clamp01(color.b / alpha)),
                alpha);
        }

        return pixels;
    }

    private static float Compress(float value)
    {
        return 1f - Mathf.Exp(-Mathf.Max(0f, value) * Exposure);
    }

    private static Color[] Render(Camera camera, Color background)
    {
        var target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        camera.backgroundColor = background;
        camera.targetTexture = target;
        camera.Render();

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        var texture = new Texture2D(Size, Size, TextureFormat.RGBAHalf, false, true);
        texture.ReadPixels(new Rect(0f, 0f, Size, Size), 0, 0);
        texture.Apply();
        RenderTexture.active = previous;
        camera.targetTexture = null;

        Color[] pixels = texture.GetPixels();
        Object.DestroyImmediate(texture);
        target.Release();
        Object.DestroyImmediate(target);
        return pixels;
    }

    // 中心から、エフェクトが映っている一番遠いところまでの割合（画面の端が1）。
    private static float GetContentRadius(Color[] pixels)
    {
        float radius = 0f;
        float half = Size * 0.5f;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                if (pixels[y * Size + x].a > EdgeAlpha)
                {
                    radius = Mathf.Max(radius, Mathf.Abs(x + 0.5f - half) / half, Mathf.Abs(y + 0.5f - half) / half);
                }
            }
        }

        return radius;
    }
}
