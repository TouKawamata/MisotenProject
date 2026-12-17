using System.IO;
using AT_Murayama.PlayerAnimation;
using AT_Murayama.PlayerAnimation.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools/RaceGoal：ゴール演出を、開いているシーンに置く。
// ・骨の階層をゲームのキャラに合わせたクリップ、アニメーションの設定2つ（3位まで・4位以下）、プレハブを、無ければ作る。
// ・プレハブをシーンに置いて参照を結び、前のゴール演出（RaceGoalDirection）を無効にする。
// 2回目以降は参照だけを結び直し、置いた着地点や設定は変えない。シーンは保存しない（変更を確かめてから自分で保存する）。
public static class GoalPresentationSetupMenu
{
    private const string MenuRoot = "Tools/RaceGoal/";
    private const string RootFolder = "Assets/Deverop/AT_Kawamata/RaceGoal";
    private const string ClipPath = RootFolder + "/Animation/kubota_yorokobi_Fixed.anim";
    private const string TopProfilePath = RootFolder + "/Data/GoalAnimation_Top3.asset";
    private const string OtherProfilePath = RootFolder + "/Data/GoalAnimation_Others.asset";
    private const string CameraPatternPath = RootFolder + "/Data/GoalCamera_Default.asset";
    private const string PrefabPath = RootFolder + "/Prefab/GoalPresentation.prefab";

    private const string CharacterFbxPath = "Assets/TeamResources/Art/Animation/kubota_yorokobi.fbx";
    private const string CameraFbxPath = "Assets/TeamResources/Art/Animation/kubota_yorokobi_kamera.fbx";
    private const string RacerProfilePath = "Assets/Deverop/AT_Murayama/PlayerAnimation/Generated/RacerAnimationProfile.asset";

    private const int TopMaxRank = 3;
    private const int OtherMaxRank = 99;
    private const int PlayerPointCount = 2;

    // 最初に置く場所。前の演出の着地点を基準にし、Playerどうしは横に並べる（m）。
    private const float PlayerSpacing = 8f;
    private const float DefaultYaw = 90f;

    // CPUの場所（Position1から見て、xが右・zが前。m）。どちらのPlayerを映しても、真後ろに重ならず左右に見えるようにずらす。
    private static readonly Vector3[] CpuOffsets =
    {
        new Vector3(-4f, 0f, -9f),
        new Vector3(4f, 0f, -9f),
        new Vector3(12f, 0f, -9f),
        new Vector3(-12f, 0f, -9f),
        new Vector3(20f, 0f, -9f),
        new Vector3(-7f, 0f, -16f),
        new Vector3(15f, 0f, -16f),
    };

    // 床の高さを測り始める高さ（着地点からの高さ）。RaceIntroSetupMenuの測定は、渡した位置の5m下から下向きに調べる。
    private const float FloorProbeHeight = 8f;

    [MenuItem(MenuRoot + "開いているシーンに置く", priority = 20)]
    public static void Place()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("GoalPresentationSetupMenu: 再生を止めてから実行してください");
            return;
        }

        var raceManager = Object.FindFirstObjectByType<RaceManager>(FindObjectsInactive.Include);
        if (raceManager == null)
        {
            Debug.LogError("GoalPresentationSetupMenu: 開いているシーンにRaceManagerがありません");
            return;
        }

        Camera gameplayCamera = raceManager.PlayerManager != null ? raceManager.PlayerManager.GetComponentInChildren<Camera>(true) : null;
        if (gameplayCamera == null)
        {
            Debug.LogError("GoalPresentationSetupMenu: PlayerのMainカメラが見つかりません", raceManager);
            return;
        }

        GameObject prefab = GetOrCreatePrefab();
        if (prefab == null)
        {
            return;
        }

        bool hasBasePoint = DisableOldDirection(out Vector3 basePosition);
        var presentation = Object.FindFirstObjectByType<GoalPresentation>(FindObjectsInactive.Include);
        if (presentation == null)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, raceManager.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(instance, "ゴール演出を置く");
            presentation = instance.GetComponent<GoalPresentation>();
            PlacePoints(presentation, hasBasePoint ? basePosition : Vector3.zero);
            if (!hasBasePoint)
            {
                Debug.LogWarning("GoalPresentationSetupMenu: 前の着地点が見つからないため、原点の近くに置きました。着地点を動かしてください", presentation);
            }
        }

        var serialized = new SerializedObject(presentation);
        serialized.FindProperty("_raceManager").objectReferenceValue = raceManager;
        serialized.FindProperty("_gameplayCamera").objectReferenceValue = gameplayCamera;
        serialized.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(raceManager.gameObject.scene);
        Selection.activeGameObject = presentation.gameObject;
        Debug.Log("GoalPresentationSetupMenu: ゴール演出を置きました（シーンは未保存）。子のPlayer_Position・CPU_を動かして着地点を決めてください", presentation);
    }

    private static GameObject GetOrCreatePrefab()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab != null)
        {
            return prefab;
        }

        var racerProfile = AssetDatabase.LoadAssetAtPath<RacerAnimationProfile>(RacerProfilePath);
        if (racerProfile == null || racerProfile.ReferenceModelPrefab == null || racerProfile.SetUpClip == null)
        {
            Debug.LogError($"GoalPresentationSetupMenu: {RacerProfilePath} か、そのReference Model Prefab・Set Up Clipがありません");
            return null;
        }

        AnimationClip characterClip = GetOrCreateCharacterClip(racerProfile.ReferenceModelPrefab);
        var cameraModel = AssetDatabase.LoadAssetAtPath<GameObject>(CameraFbxPath);
        AnimationClip cameraClip = FindClip(CameraFbxPath);
        if (characterClip == null || cameraModel == null || cameraClip == null)
        {
            Debug.LogError($"GoalPresentationSetupMenu: {CharacterFbxPath} か {CameraFbxPath} のクリップがありません");
            return null;
        }

        GoalAnimationProfile topProfile = GetOrCreateProfile(TopProfilePath, characterClip, cameraModel, cameraClip, racerProfile.SetUpClip);
        GoalAnimationProfile otherProfile = GetOrCreateProfile(OtherProfilePath, characterClip, cameraModel, cameraClip, racerProfile.SetUpClip);
        return CreatePrefab(topProfile, otherProfile);
    }

    // FBXの骨は「jnt_org/…」、ゲームのキャラは「mainRig/jnt_org/…」なので、そのままでは動かない。階層を合わせたコピーを作る。
    private static AnimationClip GetOrCreateCharacterClip(GameObject referenceModel)
    {
        var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
        if (existing != null)
        {
            return existing;
        }

        AnimationClip source = FindClip(CharacterFbxPath);
        if (source == null)
        {
            return null;
        }

        bool needsPrefix = RacerAnimationClipUtility.DoesClipNeedMainRigPrefix(source, referenceModel);
        AnimationClip fixedClip = RacerAnimationClipUtility.BuildPathNormalizedClipInMemory(source, needsPrefix, false, Path.GetFileNameWithoutExtension(ClipPath));
        return RacerAnimationClipUtility.SaveOrUpdateAnimationClipAsset(fixedClip, ClipPath);
    }

    private static AnimationClip FindClip(string path)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
        {
            if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__"))
            {
                return clip;
            }
        }

        return null;
    }

    private static GoalAnimationProfile GetOrCreateProfile(
        string path,
        AnimationClip characterClip,
        GameObject cameraModel,
        AnimationClip cameraClip,
        AnimationClip standClip)
    {
        var profile = AssetDatabase.LoadAssetAtPath<GoalAnimationProfile>(path);
        if (profile != null)
        {
            return profile;
        }

        RacerAnimationClipUtility.EnsureAssetFolderExists(RootFolder + "/Data");
        profile = ScriptableObject.CreateInstance<GoalAnimationProfile>();
        var serialized = new SerializedObject(profile);
        serialized.FindProperty("_characterClip").objectReferenceValue = characterClip;
        serialized.FindProperty("_cameraPattern").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GoalCameraPattern>(CameraPatternPath);
        serialized.FindProperty("_cameraModel").objectReferenceValue = cameraModel;
        serialized.FindProperty("_cameraClip").objectReferenceValue = cameraClip;
        serialized.FindProperty("_standClip").objectReferenceValue = standClip;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.CreateAsset(profile, path);
        return profile;
    }

    private static GameObject CreatePrefab(GoalAnimationProfile topProfile, GoalAnimationProfile otherProfile)
    {
        RacerAnimationClipUtility.EnsureAssetFolderExists(RootFolder + "/Prefab");
        var root = new GameObject(Path.GetFileNameWithoutExtension(PrefabPath));
        try
        {
            var presentation = root.AddComponent<GoalPresentation>();
            var serialized = new SerializedObject(presentation);

            SerializedProperty animations = serialized.FindProperty("_rankAnimations");
            animations.arraySize = 2;
            SetRankAnimation(animations.GetArrayElementAtIndex(0), TopMaxRank, topProfile);
            SetRankAnimation(animations.GetArrayElementAtIndex(1), OtherMaxRank, otherProfile);
            serialized.FindProperty("_cpuAnimation").objectReferenceValue = topProfile;

            CreatePoints(root.transform, serialized.FindProperty("_playerPoints"), "Player_Position", PlayerPointCount, Color.yellow);
            CreatePoints(root.transform, serialized.FindProperty("_cpuPoints"), "CPU_", CpuOffsets.Length, Color.cyan);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void SetRankAnimation(SerializedProperty element, int maxRank, GoalAnimationProfile profile)
    {
        element.FindPropertyRelative("MaxRank").intValue = maxRank;
        element.FindPropertyRelative("Profile").objectReferenceValue = profile;
    }

    private static void CreatePoints(Transform parent, SerializedProperty points, string namePrefix, int count, Color color)
    {
        points.arraySize = count;
        for (int i = 0; i < count; i++)
        {
            var pointObject = new GameObject(namePrefix + (i + 1));
            pointObject.transform.SetParent(parent, false);
            var point = pointObject.AddComponent<GoalLandingPoint>();
            var serialized = new SerializedObject(point);
            serialized.FindProperty("_gizmoColor").colorValue = color;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            points.GetArrayElementAtIndex(i).objectReferenceValue = point;
        }
    }

    // 両方が動くと、Playerの取り合いと二重の画面遷移になるので、前の演出は無効にする（消さずに残す）。
    private static bool DisableOldDirection(out Vector3 landingPosition)
    {
        landingPosition = Vector3.zero;
        var oldDirection = Object.FindFirstObjectByType<RaceGoalDirection>(FindObjectsInactive.Include);
        if (oldDirection == null)
        {
            return false;
        }

        var landingPoint = new SerializedObject(oldDirection).FindProperty("landingPoint")?.objectReferenceValue as Transform;
        bool hasLandingPoint = landingPoint != null;
        if (hasLandingPoint)
        {
            landingPosition = landingPoint.position;
        }

        if (oldDirection.gameObject.activeSelf)
        {
            Undo.RecordObject(oldDirection.gameObject, "前のゴール演出を無効にする");
            oldDirection.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(oldDirection.gameObject);
            Debug.Log($"GoalPresentationSetupMenu: 前のゴール演出（{oldDirection.name}）を無効にしました", oldDirection);
        }

        return hasLandingPoint;
    }

    private static void PlacePoints(GoalPresentation presentation, Vector3 basePosition)
    {
        Quaternion rotation = Quaternion.Euler(0f, DefaultYaw, 0f);
        var serialized = new SerializedObject(presentation);

        SerializedProperty playerPoints = serialized.FindProperty("_playerPoints");
        for (int i = 0; i < playerPoints.arraySize; i++)
        {
            PlacePoint(playerPoints.GetArrayElementAtIndex(i), basePosition + rotation * new Vector3(PlayerSpacing * i, 0f, 0f), rotation);
        }

        SerializedProperty cpuPoints = serialized.FindProperty("_cpuPoints");
        for (int i = 0; i < cpuPoints.arraySize && i < CpuOffsets.Length; i++)
        {
            PlacePoint(cpuPoints.GetArrayElementAtIndex(i), basePosition + rotation * CpuOffsets[i], rotation);
        }
    }

    private static void PlacePoint(SerializedProperty property, Vector3 position, Quaternion rotation)
    {
        var point = property.objectReferenceValue as GoalLandingPoint;
        if (point == null)
        {
            return;
        }

        bool hasFloor = RaceIntroSetupMenu.TryMeasureFloorHeight(position + Vector3.up * FloorProbeHeight, out float floorHeight, out string surfaces);
        if (hasFloor)
        {
            position.y = floorHeight;
        }

        point.transform.SetPositionAndRotation(position, rotation);
        PrefabUtility.RecordPrefabInstancePropertyModifications(point.transform);
        Debug.Log($"GoalPresentationSetupMenu: {point.name} を {position} に置きました（真下の面 {surfaces}）", point);
    }
}
