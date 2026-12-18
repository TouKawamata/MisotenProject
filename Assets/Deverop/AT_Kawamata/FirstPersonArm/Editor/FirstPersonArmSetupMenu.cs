using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Tools/FirstPersonArm/セットアップ：1人称の腕に必要な設定をして、Player.prefabに組み込む。
// 何度押しても、すでにあるものは作り直さず、足りない分だけ作る（Inspectorで調整した値は上書きしない）。
// ・レイヤー PlayerBody（11）
// ・腕のFBX（Attack_arm・Guard_arm）：マテリアル shiro を、体と同じものに割り当てる
// ・FirstPersonArm/Prefab/FirstPersonArms.prefab：腕2本と、弾を出す位置
// ・Player.prefab：Main Cameraの子に腕を置く。体をPlayerBodyレイヤーにし、Main Cameraから消す部品を付ける。
//   妨害弾の発射台のFire Delay Overrideを、腕の突き出しの長さにする（0のときだけ）
public static class FirstPersonArmSetupMenu
{
    private const string RootFolder = "Assets/Deverop/AT_Kawamata/FirstPersonArm";
    private const string PrefabFolder = RootFolder + "/Prefab";
    private const string ArmsPrefabPath = PrefabFolder + "/FirstPersonArms.prefab";
    private const string PlayerPrefabPath = "Assets/Deverop/AT_Kawamata/Prefab/Player.prefab";
    private const string AttackModelPath = "Assets/TeamResources/Art/Animation/Attack_arm.fbx";
    private const string GuardModelPath = "Assets/TeamResources/Art/Animation/Guard_arm.fbx";
    private const string ArmMaterialName = "shiro";
    private const string ArmMaterialPath = "Assets/TeamResources/Art/Materials/shiro.mat";
    private const int BodyLayer = 11;

    // アタックのクリップの、突き出しの長さ（秒。19～21コマ目）。撃つ操作をしてから弾が出るまでの時間にする。
    private const float ThrustDuration = 0.0833f;

    // 腕のモデルでの肩の位置。腕のモデルは、ここが支点になるようにずらして置く。
    private static readonly Vector3 LeftShoulderInModel = new Vector3(-0.25f, 3.7f, -0.1f);
    private static readonly Vector3 RightShoulderInModel = new Vector3(0.25f, 3.7f, -0.1f);

    // カメラから見た肩の位置・回転。左はMayaの標準のカメラでの見え方（FirstPersonArmsPresentationのAttack Field Of View）に合わせた値。
    // 右はガードの前腕が画面と平行になる値。
    private static readonly Vector3 LeftShoulderInCamera = new Vector3(-0.315f, -0.206f, 0.261f);
    private static readonly Vector3 LeftShoulderRotation = new Vector3(4.72f, -9.53f, -0.41f);
    private static readonly Vector3 RightShoulderInCamera = new Vector3(0.47f, -0.11f, 0.03f);
    private static readonly Vector3 RightShoulderRotation = new Vector3(0f, -24.6f, -8f);

    [MenuItem("Tools/FirstPersonArm/セットアップ")]
    public static void Setup()
    {
        if (!SetupLayer() || !SetupArmModel(AttackModelPath) || !SetupArmModel(GuardModelPath))
        {
            return;
        }

        GameObject armsPrefab = CreateArmsPrefab();
        if (armsPrefab == null || !SetupPlayerPrefab(armsPrefab))
        {
            return;
        }

        AssetDatabase.SaveAssets();
        Debug.Log("FirstPersonArmSetupMenu: 1人称の腕のセットアップが終わりました");
    }

    private static bool SetupLayer()
    {
        SerializedObject tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layer = tagManager.FindProperty("layers").GetArrayElementAtIndex(BodyLayer);
        if (layer.stringValue == PlayerBodyCameraFilter.BodyLayerName)
        {
            return true;
        }

        if (!string.IsNullOrEmpty(layer.stringValue))
        {
            Debug.LogError($"FirstPersonArmSetupMenu: レイヤー{BodyLayer}は {layer.stringValue} が使っているため、{PlayerBodyCameraFilter.BodyLayerName} を作れません");
            return false;
        }

        layer.stringValue = PlayerBodyCameraFilter.BodyLayerName;
        tagManager.ApplyModifiedPropertiesWithoutUndo();
        Debug.Log($"FirstPersonArmSetupMenu: レイヤー{BodyLayer}に {PlayerBodyCameraFilter.BodyLayerName} を作りました");
        return true;
    }

    private static bool SetupArmModel(string path)
    {
        ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
        Material material = AssetDatabase.LoadAssetAtPath<Material>(ArmMaterialPath);
        if (importer == null || material == null)
        {
            Debug.LogError($"FirstPersonArmSetupMenu: {path} か {ArmMaterialPath} が見つかりません");
            return false;
        }

        var identifier = new AssetImporter.SourceAssetIdentifier(typeof(Material), ArmMaterialName);
        if (importer.GetExternalObjectMap().TryGetValue(identifier, out Object current) && current != null)
        {
            return true;
        }

        importer.AddRemap(identifier, material);
        importer.SaveAndReimport();
        return true;
    }

    private static GameObject CreateArmsPrefab()
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(ArmsPrefabPath);
        if (existing != null)
        {
            return existing;
        }

        if (!AssetDatabase.IsValidFolder(PrefabFolder))
        {
            AssetDatabase.CreateFolder(RootFolder, "Prefab");
        }

        GameObject root = new GameObject("FirstPersonArms");
        try
        {
            Transform attackView = new GameObject("AttackView").transform;
            attackView.SetParent(root.transform, false);
            FirstPersonArm attackArm = CreateArm(attackView, "AttackArm", AttackModelPath, LeftShoulderInModel, LeftShoulderInCamera, LeftShoulderRotation);
            FirstPersonArm guardArm = CreateArm(root.transform, "GuardArm", GuardModelPath, RightShoulderInModel, RightShoulderInCamera, RightShoulderRotation);
            if (attackArm == null || guardArm == null)
            {
                return null;
            }

            Transform muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(root.transform, false);

            Edit(root.AddComponent<FirstPersonArmsPresentation>(), serialized =>
            {
                serialized.FindProperty("_attackArm").objectReferenceValue = attackArm;
                serialized.FindProperty("_guardArm").objectReferenceValue = guardArm;
                serialized.FindProperty("_attackView").objectReferenceValue = attackView;
                serialized.FindProperty("_muzzle").objectReferenceValue = muzzle;
            });

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, ArmsPrefabPath);
            Debug.Log($"FirstPersonArmSetupMenu: {ArmsPrefabPath} を作りました");
            return prefab;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static FirstPersonArm CreateArm(Transform parent, string name, string modelPath, Vector3 shoulderInModel, Vector3 shoulderInCamera, Vector3 shoulderRotation)
    {
        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>().FirstOrDefault(asset => !asset.name.StartsWith("__preview__"));
        if (modelAsset == null || clip == null)
        {
            Debug.LogError($"FirstPersonArmSetupMenu: {modelPath} にモデルかアニメーションがありません");
            return null;
        }

        FirstPersonArm arm = new GameObject(name).AddComponent<FirstPersonArm>();
        arm.transform.SetParent(parent, false);
        arm.transform.localPosition = shoulderInCamera;

        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, arm.transform);
        model.transform.localPosition = -shoulderInModel;

        Animator animator = model.TryGetComponent(out Animator existing) ? existing : model.AddComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        SkinnedMeshRenderer renderer = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.updateWhenOffscreen = true;

        Edit(arm, serialized =>
        {
            serialized.FindProperty("_animator").objectReferenceValue = animator;
            serialized.FindProperty("_clip").objectReferenceValue = clip;
            serialized.FindProperty("_renderer").objectReferenceValue = renderer;
            serialized.FindProperty("_shoulderPosition").vector3Value = shoulderInCamera;
            serialized.FindProperty("_shoulderRotation").vector3Value = shoulderRotation;
        });

        return arm;
    }

    private static bool SetupPlayerPrefab(GameObject armsPrefab)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            RacerManagerBase racer = root.GetComponentInChildren<RacerManagerBase>(true);
            CameraController cameraController = root.GetComponentInChildren<CameraController>(true);
            Transform model = root.transform.Find("Model");
            JammerLauncher launcher = racer != null ? racer.JammerLauncher : null;
            if (cameraController == null || model == null || launcher == null)
            {
                Debug.LogError($"FirstPersonArmSetupMenu: {PlayerPrefabPath} に、CameraController・Model・PlayerManagerのJammer Launcherのどれかが見つかりません");
                return false;
            }

            FirstPersonArmsPresentation arms = root.GetComponentInChildren<FirstPersonArmsPresentation>(true);
            if (arms == null)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(armsPrefab, cameraController.transform);
                arms = instance.GetComponent<FirstPersonArmsPresentation>();
            }

            Edit(arms, serialized => serialized.FindProperty("_racer").objectReferenceValue = racer);

            foreach (SkinnedMeshRenderer body in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                body.gameObject.layer = BodyLayer;
            }

            if (!cameraController.TryGetComponent(out PlayerBodyCameraFilter _))
            {
                cameraController.gameObject.AddComponent<PlayerBodyCameraFilter>();
            }

            Edit(launcher, serialized =>
            {
                SerializedProperty fireDelay = serialized.FindProperty("_fireDelayOverride");
                if (fireDelay.floatValue <= 0f)
                {
                    fireDelay.floatValue = ThrustDuration;
                }
            });

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Debug.Log($"FirstPersonArmSetupMenu: {PlayerPrefabPath} に1人称の腕を組み込みました");
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void Edit(Object target, System.Action<SerializedObject> edit)
    {
        SerializedObject serialized = new SerializedObject(target);
        edit(serialized);
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
