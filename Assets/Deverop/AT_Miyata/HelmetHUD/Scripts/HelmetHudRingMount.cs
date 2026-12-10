using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 円の飾りの組（HudRingStack の Prefab）を、再生中だけ指定した UI の子に付ける。
/// 一番最初の子として入れるので、その UI の元からある画像（UI_ring など）より奥に描かれる。
/// UI の Prefab は変えない。止めると外す。
/// </summary>
[DisallowMultipleComponent]
public class HelmetHudRingMount : MonoBehaviour
{
    /// <summary>付ける先と、付ける組</summary>
    [Serializable]
    private class Entry
    {
        [Tooltip("円を付ける UI（この UI の中心が円の中心になる）")]
        [SerializeField] private RectTransform _target = null;

        [Tooltip("付ける円の組（HudRingStack の Prefab）")]
        [SerializeField] private GameObject _prefab = null;

        [Tooltip("ONなら左右を反転する（左右に並ぶ UI で、傾きを左右対称にする）")]
        [SerializeField] private bool _mirror = false;

        public RectTransform Target => _target;
        public GameObject Prefab => _prefab;
        public bool Mirror => _mirror;
    }

    [Tooltip("円を付ける先の一覧")]
    [SerializeField] private Entry[] _entries = new Entry[0];

    private readonly List<GameObject> _instances = new List<GameObject>();
    private bool _started;

    private void Start()
    {
        // HelmetHudRig が OnEnable で Layer を切り替えた後に付ける（付けた円も同じ Layer にするため）
        _started = true;
        Mount();
    }

    private void OnEnable()
    {
        if (_started)
        {
            Mount();
        }
    }

    private void OnDisable()
    {
        Unmount();
    }

    private void Mount()
    {
        Unmount();

        for (int i = 0; i < _entries.Length; i++)
        {
            Entry entry = _entries[i];
            if (entry == null || entry.Target == null || entry.Prefab == null)
            {
                continue;
            }

            GameObject instance = Instantiate(entry.Prefab, entry.Target, false);
            instance.name = entry.Prefab.name;
            instance.transform.SetAsFirstSibling();

            if (entry.Mirror)
            {
                Vector3 scale = instance.transform.localScale;
                scale.x = -scale.x;
                instance.transform.localScale = scale;
            }

            SetLayerRecursively(instance.transform, entry.Target.gameObject.layer);
            _instances.Add(instance);
        }
    }

    private void Unmount()
    {
        for (int i = 0; i < _instances.Count; i++)
        {
            if (_instances[i] != null)
            {
                Destroy(_instances[i]);
            }
        }
        _instances.Clear();
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
        {
            SetLayerRecursively(root.GetChild(i), layer);
        }
    }
}
