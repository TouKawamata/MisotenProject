using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// サーバーでゲームシーンを動かすとき、CPUのレースに要らない物を起動前に止める（NetworkRaceBootstrapperが実行順-6000のAwakeで呼ぶ）。
// 残す物：RaceManager・GameLifetimeScope・コース（CourseSpline・CourseNetwork）・CPU（RacerManagerBase）・ギミック・配置・
//   妨害弾の標的（リングなど）・CPUの難易度・オンラインの部品。それ以外（Player・カメラ・UI・音・背景・演出）は止める。
// 止める判断はGameObjectの木で行う：残す部品を自分が持っていれば丸ごと残す。子孫が持っていれば子を1つずつ見る。どちらも無ければ止める。
// Playerは、残す物の下にあっても必ず止める（RaceManagerはPlayerなしで動かす）。
public static class NetworkServerScene
{
    private static readonly Type[] KeepTypes =
    {
        typeof(RaceManager),
        typeof(GameLifetimeScope),
        typeof(CourseSpline),
        typeof(CourseNetwork),
        typeof(RacerManagerBase),
        typeof(CourseGimmickBase),
        typeof(CoursePlacerBase),
        typeof(CpuDifficultyController),
        typeof(NetworkRaceBootstrapper),
    };

    // 止めた物の名前を返す（ログ用）。
    public static List<string> Strip(Scene scene)
    {
        var stopped = new List<string>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            StripRecursive(root, stopped);
        }

        foreach (PlayerManager player in UnityEngine.Object.FindObjectsByType<PlayerManager>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (player.gameObject.scene == scene)
            {
                player.gameObject.SetActive(false);
                stopped.Add(player.name);
            }
        }

        return stopped;
    }

    private static void StripRecursive(GameObject gameObject, List<string> stopped)
    {
        if (!gameObject.activeSelf)
        {
            return;
        }

        if (HasKeptComponent(gameObject))
        {
            return;
        }

        if (!HasKeptComponentInChildren(gameObject))
        {
            gameObject.SetActive(false);
            stopped.Add(gameObject.name);
            return;
        }

        foreach (Transform child in gameObject.transform)
        {
            StripRecursive(child.gameObject, stopped);
        }
    }

    private static bool HasKeptComponent(GameObject gameObject)
    {
        if (gameObject.TryGetComponent(out PlayerManager _))
        {
            return false;
        }

        foreach (Type type in KeepTypes)
        {
            if (gameObject.TryGetComponent(type, out Component _))
            {
                return true;
            }
        }

        return gameObject.TryGetComponent(out IJammerTarget _);
    }

    private static bool HasKeptComponentInChildren(GameObject gameObject)
    {
        foreach (Transform child in gameObject.GetComponentsInChildren<Transform>(true))
        {
            if (child.gameObject != gameObject && HasKeptComponent(child.gameObject))
            {
                return true;
            }
        }

        return false;
    }
}
