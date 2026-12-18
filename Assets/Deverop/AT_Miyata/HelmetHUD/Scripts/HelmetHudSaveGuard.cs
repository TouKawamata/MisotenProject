using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// 編集中に動くヘルメットHUDのコンポーネントが、つないだ状態（Canvas の設定・UI の向きなど）を保存しないための約束。
/// 保存の直前に BeforeSave で元に戻し、保存の後に AfterSave でつなぎ直す。
/// </summary>
public interface IHelmetHudSaveRestorable
{
    /// <summary>保存の直前に呼ばれる。保存してよい状態に戻す</summary>
    void BeforeSave();

    /// <summary>保存の後に呼ばれる。つなぎ直す</summary>
    void AfterSave();
}

/// <summary>
/// シーン・Prefab（Prefab モード）を保存するときに、IHelmetHudSaveRestorable を一度元に戻して、保存の後につなぎ直す。
/// 再生中は何もしない。ビルドには何も残らない。
/// </summary>
public static class HelmetHudSaveGuard
{
    private static readonly List<MonoBehaviour> Registered = new List<MonoBehaviour>();
    private static readonly List<IHelmetHudSaveRestorable> Restoring = new List<IHelmetHudSaveRestorable>();

    /// <summary>OnEnable で呼ぶ</summary>
    public static void Register(MonoBehaviour component)
    {
        if (component is IHelmetHudSaveRestorable && !Registered.Contains(component))
        {
            Registered.Add(component);
        }
    }

    /// <summary>OnDisable で呼ぶ</summary>
    public static void Unregister(MonoBehaviour component)
    {
        Registered.Remove(component);
    }

    /// <summary>指定したシーンにあるものを、保存してよい状態に戻す。Rig（カメラの付け外し）は最後に戻す</summary>
    public static void BeforeSave(Scene scene)
    {
        Restoring.Clear();
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = Registered.Count - 1; i >= 0; i--)
            {
                MonoBehaviour component = Registered[i];
                if (component == null)
                {
                    Registered.RemoveAt(i);
                    continue;
                }
                bool isRig = component is HelmetHudRig;
                if ((pass == 0) == isRig || component.gameObject.scene != scene)
                {
                    continue;
                }
                IHelmetHudSaveRestorable restorable = (IHelmetHudSaveRestorable)component;
                restorable.BeforeSave();
                Restoring.Add(restorable);
            }
        }
    }

    /// <summary>BeforeSave で戻したものを、逆の順でつなぎ直す</summary>
    public static void AfterSave()
    {
        for (int i = Restoring.Count - 1; i >= 0; i--)
        {
            if (Restoring[i] is Object unityObject && unityObject != null)
            {
                Restoring[i].AfterSave();
            }
        }
        Restoring.Clear();
    }

#if UNITY_EDITOR
    [InitializeOnLoadMethod]
    private static void Initialize()
    {
        EditorSceneManager.sceneSaving += (scene, path) =>
        {
            if (!Application.isPlaying)
            {
                BeforeSave(scene);
            }
        };
        EditorSceneManager.sceneSaved += scene => AfterSave();
        PrefabStage.prefabSaving += root =>
        {
            if (!Application.isPlaying)
            {
                BeforeSave(root.scene);
            }
        };
        PrefabStage.prefabSaved += root => AfterSave();
    }
#endif
}
