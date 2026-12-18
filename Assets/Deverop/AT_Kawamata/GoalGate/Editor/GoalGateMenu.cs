// Hierarchyで選んだCourseSplineの隣に、ゴールの表示と必要な照明を作るメニュー。
using UnityEditor;
using UnityEngine;

public static class GoalGateMenu
{
    private const string Menu = "Tools/Course/ゴールを作成/";
    private const string Root = "Assets/Deverop/AT_Kawamata/GoalGate";
    private const string Folder = Root + "/Materials";
    private const string Preferred = "Assets/Deverop/AT_Kawamata/Race/RaceSettings.asset";
    private static readonly string[] Names = { "光輪ゲート", "光の幕" };

    [MenuItem(Menu + "光輪ゲート")]
    private static void Ring()
    {
        Create(0);
    }

    [MenuItem(Menu + "光の幕")]
    private static void Curtain()
    {
        Create(1);
    }

    [MenuItem(Menu + "並べる（比較用）")]
    private static void Compare()
    {
        Create(Names.Length);
    }

    [MenuItem(Menu + "光輪ゲート", true)]
    [MenuItem(Menu + "光の幕", true)]
    [MenuItem(Menu + "並べる（比較用）", true)]
    private static bool Validate()
    {
        GameObject selected = Selection.activeGameObject;
        return selected != null && selected.scene.IsValid() && selected.GetComponent<CourseSpline>() != null;
    }

    private static void Create(int index)
    {
        if (!Validate())
        {
            return;
        }
        CourseSpline spline = Selection.activeGameObject.GetComponent<CourseSpline>();
        Material hologram = GetMaterial("M_GoalHologram", "Misoten/Goal Hologram", false);
        Material structure = GetMaterial("M_GoalStructure", "Universal Render Pipeline/Lit", true);
        if (hologram == null || structure == null)
        {
            return;
        }
        RaceSettings settings = FindSettings();
        bool compare = index == Names.Length;
        GameObject root = new GameObject(compare ? "Goal_Comparison" : "Goal_" + Names[index]);
        root.SetActive(false);
        if (root.scene != spline.gameObject.scene)
        {
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, spline.gameObject.scene);
        }
        root.transform.SetParent(spline.transform.parent, false);
        root.transform.SetSiblingIndex(spline.transform.GetSiblingIndex() + 1);
        for (int i = 0; i < Names.Length; i++)
        {
            if (!compare && i != index)
            {
                continue;
            }
            GameObject gate = root;
            if (compare)
            {
                gate = new GameObject("Goal_" + Names[i]);
                gate.transform.SetParent(root.transform, false);
            }

            GoalGateAnchor anchor = gate.AddComponent<GoalGateAnchor>();
            SerializedObject placement = new SerializedObject(anchor);
            placement.FindProperty("_courseSpline").objectReferenceValue = spline;
            placement.FindProperty("_raceSettings").objectReferenceValue = settings;
            placement.FindProperty("_offset").floatValue = compare ? -80f * i : 0;
            placement.ApplyModifiedPropertiesWithoutUndo();
            anchor.Place();

            gate.AddComponent<GoalTimeOfDayLighting>();
            GoalGateVisualBase visual;
            switch (i)
            {
                case 0:
                    visual = gate.AddComponent<GoalRingGate>();
                    break;
                case 1:
                    visual = gate.AddComponent<GoalCheckerCurtain>();
                    break;
                default:
                    throw new System.ArgumentOutOfRangeException(nameof(i));
            }
            SerializedObject display = new SerializedObject(visual);
            display.FindProperty("_hologramMaterial").objectReferenceValue = hologram;
            display.FindProperty("_structureMaterial").objectReferenceValue = structure;
            display.ApplyModifiedPropertiesWithoutUndo();
        }

        Undo.RegisterCreatedObjectUndo(root, "ゴールを作成");
        Undo.RecordObject(root, "ゴールを有効化");
        root.SetActive(true);
        Selection.activeGameObject = root;
    }

    private static RaceSettings FindSettings()
    {
        string[] ids = AssetDatabase.FindAssets("t:RaceSettings");
        RaceSettings settings = AssetDatabase.LoadAssetAtPath<RaceSettings>(Preferred);
        if (settings == null && ids.Length > 0)
        {
            settings = AssetDatabase.LoadAssetAtPath<RaceSettings>(AssetDatabase.GUIDToAssetPath(ids[0]));
        }
        if (settings != null)
        {
            Debug.Log($"GoalGateMenu: {AssetDatabase.GetAssetPath(settings)} を使用します", settings);
        }
        return settings;
    }

    private static Material GetMaterial(string name, string shaderName, bool metal)
    {
        string path = $"{Folder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
        {
            return material;
        }
        Shader shader = Shader.Find(shaderName);
        if (shader == null)
        {
            Debug.LogWarning($"GoalGateMenu: シェーダー {shaderName} が見つかりません", Selection.activeGameObject);
            return null;
        }
        if (!AssetDatabase.IsValidFolder(Folder))
        {
            AssetDatabase.CreateFolder(Root, "Materials");
        }
        material = new Material(shader);
        if (metal)
        {
            material.SetColor("_BaseColor", new Color(.18f, .19f, .22f));
            material.SetFloat("_Metallic", .85f);
            material.SetFloat("_Smoothness", .6f);
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
