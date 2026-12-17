using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Tools/RaceIntro：スタートの演出の2案（案1＝後ろから、案2＝正面から）を、開いているシーンに置く・切り替える。
// ・「開いているシーンに2案を置く」：プレハブ（無ければ作る）を置き、参照と、スタート位置の真下の床の高さを入れる。どの演出を使うかは変えない。
// ・「案1を使う」「案2を使う」「元の演出に戻す」：RaceManagerのIntroを差し替え、使わない演出のオブジェクトをOFFにする（勝手に再生されないように）。
// シーンは保存しない（変更を確かめてから自分で保存する）。
public static class RaceIntroSetupMenu
{
    private const string MenuRoot = "Tools/RaceIntro/";
    private const string PrefabFolder = "Assets/Deverop/AT_Kawamata/RaceIntro/Prefab";
    private const string RearPrefabPath = PrefabFolder + "/RaceIntro_Rear.prefab";
    private const string FrontPrefabPath = PrefabFolder + "/RaceIntro_Front.prefab";
    private const string BlinkMaterialPath = "Assets/Deverop/AT_Kawamata/RaceIntro/Material/RaceIntroBlink.mat";
    private const string BlinkShaderName = "RaceIntro/Blink";
    private const string CinematicCameraTag = "CinematicCamera";

    // 暗転の描画順。レース中のUI（最大110）より手前、ポーズメニュー（200）より奥。
    private const int FadeSortingOrder = 150;

    // 案2で、Player以外が待つ位置の後ろへの距離（m）。正面のカメラに上昇が映るように、Playerより後ろから飛び立たせる。
    private const float FrontOtherBackDistance = 25f;

    // 床とみなす面の傾き（法線のY）の下限と、スタート位置からどれだけ下を床とみなすか（m）。
    private const float MinFloorNormalY = 0.9f;
    private const float MinDepthBelowGrid = 5f;
    private const float MaxRayDistance = 300f;

    // 床として扱わない物（コースの枠・遠景の海など、名前の一部）。
    private static readonly string[] IgnoredNames = { "Course", "Ring", "Decal", "ocean" };

    [MenuItem(MenuRoot + "開いているシーンに2案を置く", priority = 20)]
    public static void PlaceBoth()
    {
        RaceManager raceManager = FindRaceManager();
        if (raceManager == null)
        {
            return;
        }

        Camera gameplayCamera = raceManager.PlayerManager != null ? raceManager.PlayerManager.GetComponentInChildren<Camera>(true) : null;
        if (gameplayCamera == null)
        {
            Debug.LogError("RaceIntroSetupMenu: PlayerのMainカメラが見つかりません", raceManager);
            return;
        }

        bool hasFloor = TryMeasureFloorHeight(raceManager, out float floorHeight);
        Place<RearViewRaceIntro>(RearPrefabPath, raceManager, gameplayCamera, hasFloor, floorHeight);
        Place<FrontViewRaceIntro>(FrontPrefabPath, raceManager, gameplayCamera, hasFloor, floorHeight);
        EditorSceneManager.MarkSceneDirty(raceManager.gameObject.scene);
        Debug.Log($"RaceIntroSetupMenu: 2案を置きました（床の高さ {(hasFloor ? floorHeight.ToString("F2") : "測れなかったため変更なし")}）。使う案はTools/RaceIntroから選んでください");
    }

    [MenuItem(MenuRoot + "案1を使う（後ろから・まばたき）", priority = 40)]
    public static void UseRear()
    {
        UseIntro(Object.FindFirstObjectByType<RearViewRaceIntro>(FindObjectsInactive.Include));
    }

    [MenuItem(MenuRoot + "案2を使う（正面から・暗転）", priority = 41)]
    public static void UseFront()
    {
        UseIntro(Object.FindFirstObjectByType<FrontViewRaceIntro>(FindObjectsInactive.Include));
    }

    [MenuItem(MenuRoot + "元の演出に戻す", priority = 42)]
    public static void UseOriginal()
    {
        UseIntro(Object.FindFirstObjectByType<TimelineRaceIntro>(FindObjectsInactive.Include));
    }

    private static RaceManager FindRaceManager()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("RaceIntroSetupMenu: 再生を止めてから実行してください");
            return null;
        }

        var raceManager = Object.FindFirstObjectByType<RaceManager>(FindObjectsInactive.Include);
        if (raceManager == null)
        {
            Debug.LogError("RaceIntroSetupMenu: 開いているシーンにRaceManagerがありません");
        }

        return raceManager;
    }

    private static void UseIntro(MonoBehaviour intro)
    {
        RaceManager raceManager = FindRaceManager();
        if (raceManager == null)
        {
            return;
        }

        if (intro == null)
        {
            Debug.LogError("RaceIntroSetupMenu: 使う演出が、開いているシーンにありません。先に「開いているシーンに2案を置く」を実行してください", raceManager);
            return;
        }

        var serialized = new SerializedObject(raceManager);
        serialized.FindProperty("_intro").objectReferenceValue = intro;
        serialized.ApplyModifiedProperties();
        SetIntroActive(Object.FindFirstObjectByType<RearViewRaceIntro>(FindObjectsInactive.Include), intro);
        SetIntroActive(Object.FindFirstObjectByType<FrontViewRaceIntro>(FindObjectsInactive.Include), intro);
        SetIntroActive(Object.FindFirstObjectByType<TimelineRaceIntro>(FindObjectsInactive.Include), intro);
        EditorSceneManager.MarkSceneDirty(raceManager.gameObject.scene);
        Debug.Log($"RaceIntroSetupMenu: スタートの演出を {intro.GetType().Name} にしました（シーンは未保存）", intro);
    }

    private static void SetIntroActive(MonoBehaviour target, MonoBehaviour usedIntro)
    {
        if (target == null)
        {
            return;
        }

        Undo.RecordObject(target.gameObject, "スタートの演出を切り替え");
        target.gameObject.SetActive(target == usedIntro);
    }

    private static void Place<T>(string prefabPath, RaceManager raceManager, Camera gameplayCamera, bool hasFloor, float floorHeight) where T : RaceIntroBase
    {
        var intro = Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
        if (intro == null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                prefab = CreatePrefab<T>(prefabPath);
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, raceManager.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(instance, "スタートの演出を置く");
            intro = instance.GetComponent<T>();
        }

        var serialized = new SerializedObject(intro);
        serialized.FindProperty("_raceManager").objectReferenceValue = raceManager;
        serialized.FindProperty("_gameplayCamera").objectReferenceValue = gameplayCamera;
        if (hasFloor)
        {
            serialized.FindProperty("_floorHeight").floatValue = floorHeight;
        }

        serialized.ApplyModifiedProperties();
    }

    private static GameObject CreatePrefab<T>(string prefabPath) where T : RaceIntroBase
    {
        Directory.CreateDirectory(PrefabFolder);
        AssetDatabase.Refresh();

        var root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
        try
        {
            var intro = root.AddComponent<T>();
            var serialized = new SerializedObject(intro);
            serialized.FindProperty("_introCamera").objectReferenceValue = CreateCamera(root.transform);

            if (intro is RearViewRaceIntro)
            {
                serialized.FindProperty("_blink").objectReferenceValue = CreateBlink(root.transform);
            }

            if (intro is FrontViewRaceIntro)
            {
                serialized.FindProperty("_fade").objectReferenceValue = CreateFade(root.transform);
                serialized.FindProperty("_otherBackDistance").floatValue = FrontOtherBackDistance;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // 演出の間だけ有効にするので、最初は切っておく。
    private static Camera CreateCamera(Transform parent)
    {
        var cameraObject = new GameObject("IntroCamera") { tag = CinematicCameraTag };
        cameraObject.transform.SetParent(parent, false);

        var camera = cameraObject.AddComponent<Camera>();
        camera.fieldOfView = 50f;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 1000f;
        camera.enabled = false;
        cameraObject.AddComponent<AudioListener>().enabled = false;
        camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        return camera;
    }

    internal static RaceIntroBlink CreateBlink(Transform parent)
    {
        var canvasObject = new GameObject("BlinkCanvas", typeof(Canvas), typeof(RaceIntroBlink));
        canvasObject.transform.SetParent(parent, false);
        Canvas canvas = SetUpFadeCanvas(canvasObject);
        Image image = CreateFullScreenImage(canvasObject.transform, "Eyelid");
        Material material = LoadOrCreateBlinkMaterial();
        image.material = material;

        var blink = canvasObject.GetComponent<RaceIntroBlink>();
        var serialized = new SerializedObject(blink);
        serialized.FindProperty("_canvas").objectReferenceValue = canvas;
        serialized.FindProperty("_image").objectReferenceValue = image;
        serialized.FindProperty("_material").objectReferenceValue = material;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return blink;
    }

    private static Material LoadOrCreateBlinkMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(BlinkMaterialPath);
        if (material == null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(BlinkMaterialPath));
            AssetDatabase.Refresh();
            material = new Material(Shader.Find(BlinkShaderName));
            AssetDatabase.CreateAsset(material, BlinkMaterialPath);
        }

        return material;
    }

    private static Canvas SetUpFadeCanvas(GameObject canvasObject)
    {
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = FadeSortingOrder;
        canvas.enabled = false;
        return canvas;
    }

    private static Image CreateFullScreenImage(Transform parent, string imageName)
    {
        var imageObject = new GameObject(imageName, typeof(Image));
        imageObject.transform.SetParent(parent, false);
        var image = imageObject.GetComponent<Image>();
        image.color = Color.black;
        image.raycastTarget = false;
        image.rectTransform.anchorMin = Vector2.zero;
        image.rectTransform.anchorMax = Vector2.one;
        image.rectTransform.offsetMin = Vector2.zero;
        image.rectTransform.offsetMax = Vector2.zero;
        return image;
    }

    private static RaceIntroFade CreateFade(Transform parent)
    {
        var canvasObject = new GameObject("FadeCanvas", typeof(Canvas), typeof(CanvasGroup), typeof(RaceIntroFade));
        canvasObject.transform.SetParent(parent, false);
        Canvas canvas = SetUpFadeCanvas(canvasObject);

        var canvasGroup = canvasObject.GetComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        CreateFullScreenImage(canvasObject.transform, "Black");

        var fade = canvasObject.GetComponent<RaceIntroFade>();
        var serialized = new SerializedObject(fade);
        serialized.FindProperty("_canvas").objectReferenceValue = canvas;
        serialized.FindProperty("_canvasGroup").objectReferenceValue = canvasGroup;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return fade;
    }

    // Playerのスタート位置の真下にある床の高さを測る。スタジアムに当たり判定が無くても測れるように、仮のMeshColliderを作って調べる。
    private static bool TryMeasureFloorHeight(RaceManager raceManager, out float floorHeight)
    {
        floorHeight = 0f;
        bool hasFloor = false;
        var serialized = new SerializedObject(raceManager);
        var spline = serialized.FindProperty("_courseSpline").objectReferenceValue as CourseSpline;
        var settings = serialized.FindProperty("_settings").objectReferenceValue as RaceSettings;
        if (spline == null || settings == null)
        {
            Debug.LogError("RaceIntroSetupMenu: RaceManagerのCourse Spline / Settingsが未設定のため、床の高さを測れません", raceManager);
            return false;
        }

        // 他のレーサーの真下の高さは、Playerの真下と違いすぎないかを確かめられるように、ログに出す。
        var grid = new StartGrid(spline, settings);
        int playerGridIndex = settings.PlacePlayerLast ? raceManager.CpuRacers.Count : settings.PlayerGridIndex;
        for (int i = 0; i <= raceManager.CpuRacers.Count; i++)
        {
            grid.GetPose(i, out Vector3 gridPosition, out _);
            bool hasHit = TryMeasureFloorHeight(gridPosition, out float height, out string surfaces);
            Debug.Log($"RaceIntroSetupMenu: グリッド{i} {gridPosition} の真下の面 {surfaces}");
            if (i == playerGridIndex && hasHit)
            {
                floorHeight = height;
                hasFloor = true;
            }
        }

        if (!hasFloor)
        {
            Debug.LogWarning("RaceIntroSetupMenu: Playerのスタート位置の真下に床が見つかりません。Floor Heightを手で入れてください", raceManager);
        }

        return hasFloor;
    }

    internal static bool TryMeasureFloorHeight(Vector3 gridPosition, out float floorHeight, out string surfaces)
    {
        floorHeight = 0f;
        surfaces = "なし";
        var ray = new Ray(gridPosition + Vector3.down * MinDepthBelowGrid, Vector3.down);
        var hits = new List<(string name, float height)>();
        foreach (MeshFilter filter in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            if (filter.sharedMesh == null || IsIgnored(filter.transform) || !filter.TryGetComponent(out MeshRenderer renderer) ||
                !renderer.bounds.IntersectRay(ray))
            {
                continue;
            }

            CollectFloorHits(filter, ray, hits);
        }

        if (hits.Count == 0)
        {
            return false;
        }

        // 一番上の面を床にする。
        hits.Sort((a, b) => b.height.CompareTo(a.height));
        floorHeight = hits[0].height;
        surfaces = string.Join("、", hits.ConvertAll(hit => $"{hit.name} {hit.height:F2}"));
        return true;
    }

    private static void CollectFloorHits(MeshFilter filter, Ray ray, List<(string name, float height)> hits)
    {
        var probe = new GameObject("FloorProbe") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            probe.transform.SetPositionAndRotation(filter.transform.position, filter.transform.rotation);
            probe.transform.localScale = filter.transform.lossyScale;
            var collider = probe.AddComponent<MeshCollider>();
            collider.sharedMesh = filter.sharedMesh;
            Physics.SyncTransforms();
            if (collider.Raycast(ray, out RaycastHit hit, MaxRayDistance) && hit.normal.y >= MinFloorNormalY)
            {
                hits.Add((filter.name, hit.point.y));
            }
        }
        finally
        {
            Object.DestroyImmediate(probe);
        }
    }

    private static bool IsIgnored(Transform target)
    {
        for (Transform current = target; current != null; current = current.parent)
        {
            foreach (string ignoredName in IgnoredNames)
            {
                if (current.name.Contains(ignoredName))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
