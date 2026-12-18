using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ヘルメットHUDの Prefab を組み立てるメニューと、シーンの RaceHUD を HelmetHUD に置き換えるメニュー。
/// メニュー：Tools/HelmetHUD/
/// </summary>
public static class HelmetHudPrefabBuilder
{
    // アセットは GUID で探す（フォルダを動かしても使えるように）
    private const string RaceHudGuid = "3a4418e54d58ad145a298145c78696f1";      // AT_Miyata/UI/Prefabs/RaceHUD.prefab
    private const string RingsGuid = "2e7757a3b33b46889628486c9edd35a0";        // AT_Miyata/HelmetHUD/Prefabs/HudRings_Charge.prefab
    private const string CompositeShaderGuid = "0c66136181f34ae6b8542127510e93d6"; // AT_Miyata/HelmetHUD/Shaders/HelmetHudComposite.shader
    private const string PartScanShaderGuid = "ea992c3f720340ba8817c4ab0f217313";  // AT_Miyata/HelmetHUD/Shaders/HudPartScan.shader
    private const string HelmetHudFileName = "HelmetHUD.prefab";               // HudRings_Charge と同じフォルダに作る

    /// <summary>円の組を付ける UI（RaceHUD の中の名前）と、左右反転するか</summary>
    private static readonly (string Name, bool Mirror)[] RingTargets =
    {
        ("BoostHUD", false),
        ("ShieldHUD", true),
    };

    [MenuItem("Tools/HelmetHUD/HelmetHUD の Prefab を作る")]
    private static void BuildPrefab()
    {
        GameObject raceHudAsset = LoadByGuid<GameObject>(RaceHudGuid, "RaceHUD.prefab");
        GameObject ringsAsset = LoadByGuid<GameObject>(RingsGuid, "HudRings_Charge.prefab");
        Shader compositeShader = LoadByGuid<Shader>(CompositeShaderGuid, "HelmetHudComposite.shader");
        if (raceHudAsset == null || ringsAsset == null || compositeShader == null)
        {
            return;
        }

        string path = GetHelmetHudPath();
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null &&
            !EditorUtility.DisplayDialog("HelmetHUD", $"{path} はもうあります。作り直しますか？\n（Prefab の中で変えた値は消えます）", "作り直す", "やめる"))
        {
            return;
        }

        // 組み立てるあいだは OFF にしておく（HelmetHudRig・HudRingStack を動かさない）
        GameObject root = new GameObject("HelmetHUD");
        root.SetActive(false);
        try
        {
            // HUD 専用カメラ（保存するときは OFF。HelmetHudRig が ON にする）
            GameObject cameraObject = new GameObject("HelmetHud_Camera");
            cameraObject.transform.SetParent(root.transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, -10000f, 0f);
            Camera hudCamera = cameraObject.AddComponent<Camera>();
            hudCamera.clearFlags = CameraClearFlags.SolidColor;
            hudCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            hudCamera.cullingMask = 0;
            hudCamera.fieldOfView = 30f;
            hudCamera.nearClipPlane = 0.1f;
            hudCamera.farClipPlane = 50f;
            hudCamera.allowHDR = false;
            hudCamera.allowMSAA = false;
            hudCamera.useOcclusionCulling = false;
            hudCamera.enabled = false;
            UniversalAdditionalCameraData cameraData = hudCamera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = false;
            cameraData.renderShadows = false;

            // RenderTexture を画面に重ねる Canvas（保存するときは OFF）
            GameObject compositeObject = new GameObject("HelmetHud_Composite");
            compositeObject.layer = LayerMask.NameToLayer("UI");
            compositeObject.transform.SetParent(root.transform, false);
            Canvas compositeCanvas = compositeObject.AddComponent<Canvas>();
            compositeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            compositeCanvas.sortingOrder = 0;
            compositeCanvas.enabled = false;

            GameObject imageObject = new GameObject("HelmetHud_Image");
            imageObject.layer = compositeObject.layer;
            imageObject.transform.SetParent(compositeObject.transform, false);
            RectTransform imageRect = imageObject.AddComponent<RectTransform>();
            imageRect.anchorMin = Vector2.zero;
            imageRect.anchorMax = Vector2.one;
            imageRect.offsetMin = Vector2.zero;
            imageRect.offsetMax = Vector2.zero;
            RawImage compositeImage = imageObject.AddComponent<RawImage>();
            compositeImage.raycastTarget = false;

            // RaceHUD（今の Prefab をそのまま入れる）と、円の組
            GameObject raceHud = (GameObject)PrefabUtility.InstantiatePrefab(raceHudAsset, root.transform);
            raceHud.name = raceHudAsset.name;
            Canvas raceCanvas = raceHud.GetComponent<Canvas>();
            if (raceCanvas == null)
            {
                Debug.LogError("[HelmetHUD] RaceHUD の一番上に Canvas がありません。");
                return;
            }
            foreach ((string name, bool mirror) in RingTargets)
            {
                Transform target = FindDescendant(raceHud.transform, name);
                if (target == null)
                {
                    Debug.LogWarning($"[HelmetHUD] RaceHUD の中に {name} がないので、円の組を付けません。");
                    continue;
                }
                GameObject rings = (GameObject)PrefabUtility.InstantiatePrefab(ringsAsset, target);
                rings.name = ringsAsset.name;
                rings.transform.SetAsFirstSibling(); // UI_ring などより奥に描く
                if (mirror)
                {
                    Vector3 scale = rings.transform.localScale;
                    scale.x = -Mathf.Abs(scale.x);
                    rings.transform.localScale = scale;
                }
                rings.layer = target.gameObject.layer;
            }

            // 前方の敵の表示
            AddTargetTracker(raceHud);

            // 土台
            HelmetHudRig rig = root.AddComponent<HelmetHudRig>();
            SerializedObject rigObject = new SerializedObject(rig);
            SerializedProperty targets = rigObject.FindProperty("_targets");
            targets.arraySize = 1;
            targets.GetArrayElementAtIndex(0).objectReferenceValue = raceCanvas;
            rigObject.FindProperty("_hudCamera").objectReferenceValue = hudCamera;
            rigObject.FindProperty("_compositeCanvas").objectReferenceValue = compositeCanvas;
            rigObject.FindProperty("_compositeImage").objectReferenceValue = compositeImage;
            rigObject.FindProperty("_compositeShader").objectReferenceValue = compositeShader;
            rigObject.ApplyModifiedPropertiesWithoutUndo();

            // 起動アニメ（再生中だけ動く）。HUD 本体と、ミニマップ・残弾表示
            root.AddComponent<HelmetHudBoot>();
            AddPartBoot(root);

            // ON の状態で保存する。ON にすると Rig・円の組が動き出すので、保存の直前に元へ戻す
            root.SetActive(true);
            HelmetHudSaveGuard.BeforeSave(root.scene);
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
            HelmetHudSaveGuard.AfterSave();
            if (!success)
            {
                Debug.LogError($"[HelmetHUD] {path} を保存できませんでした。");
                return;
            }
            Debug.Log($"[HelmetHUD] {path} を作りました。", saved);
            EditorGUIUtility.PingObject(saved);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [MenuItem("Tools/HelmetHUD/HelmetHUD に前方の敵の表示を足す")]
    private static void AddTargetTrackerToPrefab()
    {
        GameObject raceHudAsset = LoadByGuid<GameObject>(RaceHudGuid, "RaceHUD.prefab");
        string path = GetHelmetHudPath();
        if (raceHudAsset == null)
        {
            return;
        }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
        {
            EditorUtility.DisplayDialog("HelmetHUD", "先に「HelmetHUD の Prefab を作る」を実行してください。", "OK");
            return;
        }

        // Prefab を作り直さずに、中の RaceHUD に足すだけ（Prefab の中で変えた値はそのまま）
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (root.GetComponentInChildren<HudTargetTracker>(true) != null)
            {
                EditorUtility.DisplayDialog("HelmetHUD", "HelmetHUD にはもう前方の敵の表示（HudTargetTracker）があります。", "OK");
                return;
            }
            GameObject raceHud = FindRaceHudIn(root, raceHudAsset);
            if (raceHud == null)
            {
                Debug.LogError("[HelmetHUD] HelmetHUD の中に RaceHUD がありません。Prefab を作り直してください。");
                return;
            }

            AddTargetTracker(raceHud);
            HelmetHudSaveGuard.BeforeSave(root.scene);
            PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
            HelmetHudSaveGuard.AfterSave();
            if (success)
            {
                Debug.Log($"[HelmetHUD] {path} の RaceHUD に HudTargets（前方の敵の表示）を足しました。");
            }
            else
            {
                Debug.LogError($"[HelmetHUD] {path} を保存できませんでした。");
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    [MenuItem("Tools/HelmetHUD/HelmetHUD に起動アニメを足す（ミニマップ・残弾表示も）")]
    private static void AddBootToPrefab()
    {
        string path = GetHelmetHudPath();
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
        {
            EditorUtility.DisplayDialog("HelmetHUD", "先に「HelmetHUD の Prefab を作る」を実行してください。", "OK");
            return;
        }

        // Prefab を作り直さずに、一番上に足すだけ（Prefab の中で変えた値はそのまま）
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            // ないものだけ足す
            List<string> added = new List<string>();
            if (root.GetComponent<HelmetHudBoot>() == null)
            {
                root.AddComponent<HelmetHudBoot>();
                added.Add("HelmetHudBoot（HUD 本体）");
            }
            if (root.GetComponent<HudPartBoot>() == null)
            {
                AddPartBoot(root);
                added.Add("HudPartBoot（ミニマップ・残弾表示）");
            }
            if (added.Count == 0)
            {
                EditorUtility.DisplayDialog("HelmetHUD", "HelmetHUD にはもう起動アニメ（HelmetHudBoot・HudPartBoot）があります。", "OK");
                return;
            }

            HelmetHudSaveGuard.BeforeSave(root.scene);
            PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
            HelmetHudSaveGuard.AfterSave();
            if (success)
            {
                Debug.Log($"[HelmetHUD] {path} の一番上に {string.Join("・", added)} を足しました。");
            }
            else
            {
                Debug.LogError($"[HelmetHUD] {path} を保存できませんでした。");
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>ミニマップ・残弾表示の起動アニメを足し、横縞のシェーダーを入れる</summary>
    private static void AddPartBoot(GameObject root)
    {
        HudPartBoot partBoot = root.AddComponent<HudPartBoot>();
        Shader scanShader = LoadByGuid<Shader>(PartScanShaderGuid, "HudPartScan.shader");
        if (scanShader != null)
        {
            SerializedObject serialized = new SerializedObject(partBoot);
            serialized.FindProperty("_scanShader").objectReferenceValue = scanShader;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    /// <summary>RaceHUD の一番最初の子に、画面いっぱいの HudTargets（HudTargetTracker）を置く。ほかの UI より奥に描く</summary>
    private static void AddTargetTracker(GameObject raceHud)
    {
        GameObject targets = new GameObject("HudTargets", typeof(RectTransform));
        targets.layer = raceHud.layer;
        RectTransform rect = (RectTransform)targets.transform;
        rect.SetParent(raceHud.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.SetAsFirstSibling();
        targets.AddComponent<HudTargetTracker>();
    }

    [MenuItem("Tools/HelmetHUD/開いているシーンの RaceHUD を HelmetHUD に置き換える")]
    private static void ReplaceInScene()
    {
        GameObject raceHudAsset = LoadByGuid<GameObject>(RaceHudGuid, "RaceHUD.prefab");
        GameObject helmetAsset = AssetDatabase.LoadAssetAtPath<GameObject>(GetHelmetHudPath());
        if (raceHudAsset == null)
        {
            return;
        }
        if (helmetAsset == null)
        {
            EditorUtility.DisplayDialog("HelmetHUD", "先に「HelmetHUD の Prefab を作る」を実行してください。", "OK");
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        List<GameObject> oldHuds = FindRaceHudInstances(scene, raceHudAsset);
        List<GameObject> oldRigs = FindStandaloneRigs(scene, helmetAsset);
        if (oldHuds.Count == 0 && oldRigs.Count == 0)
        {
            EditorUtility.DisplayDialog("HelmetHUD", $"シーン「{scene.name}」に、置き換える RaceHUD がありません。", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("HelmetHUD",
                $"シーン「{scene.name}」で次を行います（Undo で戻せます）。\n" +
                $"・RaceHUD {oldHuds.Count} 個を HelmetHUD に置き換える（シーンでの変更・参照は引き継ぐ）\n" +
                $"・前の作りの HelmetHudRig {oldRigs.Count} 個を消す",
                "置き換える", "やめる"))
        {
            return;
        }

        Undo.SetCurrentGroupName("RaceHUD を HelmetHUD に置き換え");
        int group = Undo.GetCurrentGroup();

        // 前の作り（シーンに置いた HelmetHudRig と HelmetHudRingMount）を消す。先に消して、RaceHUD の Canvas を元に戻させる
        foreach (GameObject oldRig in oldRigs)
        {
            RemoveOldRig(oldRig);
        }

        foreach (GameObject oldHud in oldHuds)
        {
            ReplaceRaceHud(scene, oldHud, raceHudAsset, helmetAsset);
        }

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
    }

    /// <summary>1つの RaceHUD を HelmetHUD に置き換える。シーンでの変更（値・参照）を、HelmetHUD の中の RaceHUD に写す</summary>
    private static void ReplaceRaceHud(Scene scene, GameObject oldHud, GameObject raceHudAsset, GameObject helmetAsset)
    {
        string raceHudPath = AssetDatabase.GetAssetPath(raceHudAsset);

        GameObject helmet = (GameObject)PrefabUtility.InstantiatePrefab(helmetAsset, scene);
        Undo.RegisterCreatedObjectUndo(helmet, "HelmetHUD を置く");
        helmet.transform.SetParent(oldHud.transform.parent, false);
        helmet.transform.SetSiblingIndex(oldHud.transform.GetSiblingIndex());

        GameObject newHud = FindRaceHudIn(helmet, raceHudAsset);
        if (newHud == null)
        {
            Debug.LogError("[HelmetHUD] HelmetHUD の中に RaceHUD がありません。Prefab を作り直してください。", helmet);
            return;
        }

        // RaceHUD.prefab の中の同じものどうしを対応させる
        Dictionary<Object, Object> oldBySource = MapBySource(oldHud, raceHudPath);
        Dictionary<Object, Object> newBySource = MapBySource(newHud, raceHudPath);
        Dictionary<Object, Object> oldToNew = new Dictionary<Object, Object>();
        foreach (KeyValuePair<Object, Object> pair in oldBySource)
        {
            if (newBySource.TryGetValue(pair.Key, out Object counterpart))
            {
                oldToNew[pair.Value] = counterpart;
            }
        }

        // シーンで変えていた値を写す（中を指す参照は、新しい方の同じものに付け替える）
        PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(oldHud) ?? new PropertyModification[0];
        Dictionary<Object, SerializedObject> serializedNew = new Dictionary<Object, SerializedObject>();
        int copied = 0;
        foreach (PropertyModification modification in modifications)
        {
            if (modification.target == null ||
                !oldBySource.TryGetValue(SourceIn(modification.target, raceHudPath) ?? modification.target, out Object oldObject) ||
                !oldToNew.TryGetValue(oldObject, out Object newObject))
            {
                continue;
            }

            SerializedProperty oldProperty = new SerializedObject(oldObject).FindProperty(modification.propertyPath);
            if (oldProperty == null)
            {
                continue;
            }
            if (!serializedNew.TryGetValue(newObject, out SerializedObject newSerialized))
            {
                newSerialized = new SerializedObject(newObject);
                serializedNew[newObject] = newSerialized;
            }
            newSerialized.CopyFromSerializedProperty(oldProperty);
            if (oldProperty.propertyType == SerializedPropertyType.ObjectReference &&
                oldProperty.objectReferenceValue != null &&
                oldToNew.TryGetValue(oldProperty.objectReferenceValue, out Object remapped))
            {
                newSerialized.FindProperty(modification.propertyPath).objectReferenceValue = remapped;
            }
            copied++;
        }
        foreach (SerializedObject serialized in serializedNew.Values)
        {
            serialized.ApplyModifiedProperties();
        }

        // シーンのほかのものから RaceHUD の中への参照を、新しい方に付け替える
        int relinked = RelinkSceneReferences(scene, oldHud, helmet, oldToNew);

        if (PrefabUtility.GetAddedGameObjects(oldHud).Count > 0 ||
            PrefabUtility.GetAddedComponents(oldHud).Count > 0 ||
            PrefabUtility.GetRemovedComponents(oldHud).Count > 0)
        {
            Debug.LogWarning("[HelmetHUD] 元の RaceHUD に、シーンで足した・消したオブジェクトやコンポーネントがありました。これは引き継いでいないので、手で直してください。", helmet);
        }

        Undo.DestroyObjectImmediate(oldHud);
        Debug.Log($"[HelmetHUD] RaceHUD を HelmetHUD に置き換えました（値の変更 {copied} 件・参照の付け替え {relinked} 件を引き継ぎ）。", helmet);
    }

    /// <summary>シーンのほかのコンポーネントが old の中を指していたら、新しい方の同じものに付け替える</summary>
    private static int RelinkSceneReferences(Scene scene, GameObject oldHud, GameObject helmet, Dictionary<Object, Object> oldToNew)
    {
        int count = 0;
        foreach (GameObject rootObject in scene.GetRootGameObjects())
        {
            foreach (Component component in rootObject.GetComponentsInChildren<Component>(true))
            {
                if (component == null ||
                    component.transform.IsChildOf(oldHud.transform) ||
                    component.transform.IsChildOf(helmet.transform))
                {
                    continue;
                }
                SerializedObject serialized = new SerializedObject(component);
                SerializedProperty property = serialized.GetIterator();
                bool changed = false;
                while (property.Next(true))
                {
                    if (property.propertyType == SerializedPropertyType.ObjectReference &&
                        property.objectReferenceValue != null &&
                        oldToNew.TryGetValue(property.objectReferenceValue, out Object remapped))
                    {
                        property.objectReferenceValue = remapped;
                        changed = true;
                        count++;
                    }
                }
                if (changed)
                {
                    serialized.ApplyModifiedProperties();
                }
            }
        }
        return count;
    }

    /// <summary>前の作りの HelmetHudRig（シーンに直接置いたもの）を消す。ほかに何もなければ GameObject ごと消す</summary>
    private static void RemoveOldRig(GameObject oldRig)
    {
        HelmetHudRig rig = oldRig.GetComponent<HelmetHudRig>();
        if (rig != null)
        {
            Undo.DestroyObjectImmediate(rig);
        }
        // HelmetHudRingMount（スクリプトはもうない）
        Undo.RegisterCompleteObjectUndo(oldRig, "前の HelmetHudRig を消す");
        GameObjectUtility.RemoveMonoBehavioursWithMissingScript(oldRig);

        if (oldRig.transform.childCount == 0 && oldRig.GetComponents<Component>().Length == 1)
        {
            Undo.DestroyObjectImmediate(oldRig);
        }
    }

    /// <summary>シーンにある RaceHUD の Prefab のインスタンス（一番外側のもの）</summary>
    private static List<GameObject> FindRaceHudInstances(Scene scene, GameObject raceHudAsset)
    {
        List<GameObject> found = new List<GameObject>();
        foreach (GameObject rootObject in scene.GetRootGameObjects())
        {
            foreach (Transform t in rootObject.GetComponentsInChildren<Transform>(true))
            {
                GameObject go = t.gameObject;
                if (PrefabUtility.GetOutermostPrefabInstanceRoot(go) == go &&
                    PrefabUtility.GetCorrespondingObjectFromSource(go) == raceHudAsset)
                {
                    found.Add(go);
                }
            }
        }
        return found;
    }

    /// <summary>HelmetHUD のインスタンスの中の RaceHUD</summary>
    private static GameObject FindRaceHudIn(GameObject helmet, GameObject raceHudAsset)
    {
        foreach (Transform t in helmet.GetComponentsInChildren<Transform>(true))
        {
            GameObject go = t.gameObject;
            if (PrefabUtility.IsAnyPrefabInstanceRoot(go) && PrefabUtility.GetCorrespondingObjectFromOriginalSource(go) == raceHudAsset)
            {
                return go;
            }
        }
        return null;
    }

    /// <summary>HelmetHUD の Prefab から来ていない HelmetHudRig（前の作り）</summary>
    private static List<GameObject> FindStandaloneRigs(Scene scene, GameObject helmetAsset)
    {
        List<GameObject> found = new List<GameObject>();
        foreach (GameObject rootObject in scene.GetRootGameObjects())
        {
            foreach (HelmetHudRig rig in rootObject.GetComponentsInChildren<HelmetHudRig>(true))
            {
                GameObject outer = PrefabUtility.GetOutermostPrefabInstanceRoot(rig.gameObject);
                if (outer == null || PrefabUtility.GetCorrespondingObjectFromSource(outer) != helmetAsset)
                {
                    found.Add(rig.gameObject);
                }
            }
        }
        return found;
    }

    /// <summary>インスタンスの中の GameObject・コンポーネントを、RaceHUD.prefab の中の元のものから引けるようにする</summary>
    private static Dictionary<Object, Object> MapBySource(GameObject instanceRoot, string raceHudPath)
    {
        Dictionary<Object, Object> map = new Dictionary<Object, Object>();
        foreach (Transform t in instanceRoot.GetComponentsInChildren<Transform>(true))
        {
            Add(t.gameObject);
            foreach (Component component in t.GetComponents<Component>())
            {
                Add(component);
            }
        }
        return map;

        void Add(Object instanceObject)
        {
            if (instanceObject == null)
            {
                return;
            }
            Object source = SourceIn(instanceObject, raceHudPath);
            if (source != null && !map.ContainsKey(source))
            {
                map[source] = instanceObject;
            }
        }
    }

    /// <summary>元をたどって、指定した Prefab のファイルの中のものを返す（なければ null）</summary>
    private static Object SourceIn(Object obj, string assetPath)
    {
        Object current = obj;
        for (int i = 0; i < 16 && current != null; i++)
        {
            if (AssetDatabase.GetAssetPath(current) == assetPath)
            {
                return current;
            }
            current = PrefabUtility.GetCorrespondingObjectFromSource(current);
        }
        return null;
    }

    private static Transform FindDescendant(Transform parent, string name)
    {
        foreach (Transform t in parent.GetComponentsInChildren<Transform>(true))
        {
            if (t != parent && t.name == name)
            {
                return t;
            }
        }
        return null;
    }

    private static string GetHelmetHudPath()
    {
        string ringsPath = AssetDatabase.GUIDToAssetPath(RingsGuid);
        string folder = string.IsNullOrEmpty(ringsPath) ? "Assets" : System.IO.Path.GetDirectoryName(ringsPath).Replace('\\', '/');
        return folder + "/" + HelmetHudFileName;
    }

    private static T LoadByGuid<T>(string guid, string label) where T : Object
    {
        string path = AssetDatabase.GUIDToAssetPath(guid);
        T asset = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null)
        {
            Debug.LogError($"[HelmetHUD] {label} が見つかりません（GUID {guid}）。");
        }
        return asset;
    }
}
