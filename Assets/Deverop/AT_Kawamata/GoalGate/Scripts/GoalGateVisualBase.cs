// ゲートのルートに付ける各表示の共通処理。子部品の寿命と発光設定を管理する。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[ExecuteAlways]
[DisallowMultipleComponent]
public abstract class GoalGateVisualBase : MonoBehaviour
{
    [Header("共通設定")]
    [Tooltip("発光部品に共有するマテリアル")]
    [SerializeField] private Material _hologramMaterial;
    [Tooltip("金属部品に共有するマテリアル")]
    [SerializeField] private Material _structureMaterial;
    [Range(.1f, 2f)]
    [Tooltip("トンネル半径に対する倍率")]
    [SerializeField] private float _radiusScale = 1f;

    protected abstract float DefaultScale { get; }
    protected Transform Parts { get; private set; }
    private Mesh _cube;
    private Mesh _sphere;
    protected Mesh Cube => _cube != null ? _cube : _cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
    protected Mesh Sphere => _sphere != null ? _sphere : _sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");

    private GoalGateAnchor _anchor;
    private GoalTimeOfDayLighting _lighting;
    private readonly HashSet<Mesh> _meshes = new HashSet<Mesh>();
    private readonly List<(MeshRenderer renderer, MaterialPropertyBlock block)> _parts = new List<(MeshRenderer, MaterialPropertyBlock)>();
    private bool _dirty;
    private bool _warnedMaterial;

    protected virtual void Reset()
    {
        _radiusScale = DefaultScale;
        _dirty = true;
    }

    protected virtual void OnEnable()
    {
        _anchor = GetComponent<GoalGateAnchor>();
        _lighting = GetComponent<GoalTimeOfDayLighting>();
        if (_anchor != null)
        {
            _anchor.Moved += MarkDirty;
        }
        Rebuild();
    }

    protected virtual void OnDisable()
    {
        if (_anchor != null)
        {
            _anchor.Moved -= MarkDirty;
        }
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            // 親の無効化中は階層を変更せず、今回の部品だけを後で解放する。
            Transform group = Parts;
            Mesh[] meshes = new Mesh[_meshes.Count];
            _meshes.CopyTo(meshes);
            Parts = null;
            _parts.Clear();
            _meshes.Clear();
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (group != null && (this == null || !isActiveAndEnabled))
                {
                    DestroyImmediate(group.gameObject);
                }
                foreach (Mesh mesh in meshes)
                {
                    if (mesh != null)
                    {
                        DestroyImmediate(mesh);
                    }
                }
            };
            return;
        }
#endif
        Clear();
    }

    protected void OnValidate()
    {
        MarkDirty();
    }

    private void MarkDirty()
    {
        _dirty = true;
    }

    [ContextMenu("ゴールを作り直す")]
    public void Rebuild()
    {
        MarkDirty();
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
        }
#endif
    }

    private void RebuildParts()
    {
        Clear();
        _dirty = false;
        if (_hologramMaterial == null)
        {
            if (!_warnedMaterial)
            {
                Debug.LogWarning($"GoalGateVisualBase: ホログラムのマテリアルが未設定のため部品を作成できません", this);
                _warnedMaterial = true;
            }
            return;
        }
        Parts = CreateGroup(GetType().Name + "_Parts", transform);
        BuildParts((_anchor != null ? _anchor.TunnelRadius : 30f) * _radiusScale);
    }

    protected abstract void BuildParts(float radius);

    protected virtual void Animate(float deltaTime, GoalLightingState light)
    {
    }

    protected void LateUpdate()
    {
        if (_dirty)
        {
            RebuildParts();
        }
        if (Parts == null)
        {
            return;
        }

        GoalLightingState light = _lighting != null ? _lighting.GetState() :
            new GoalLightingState { Intensity = 1, Tint = Color.white, Body = 1, Hour = 1 };
        Animate(Application.isPlaying ? Time.deltaTime : 0, light);
        foreach (var part in _parts)
        {
            part.block.SetFloat("_TimeIntensity", light.Intensity);
            part.block.SetColor("_TimeTint", light.Tint);
            part.block.SetFloat("_TimeBody", light.Body);
            part.block.SetFloat("_LampAmount", light.LampAmount);
            part.renderer.SetPropertyBlock(part.block);
        }
    }

    protected Transform CreateGroup(string partName, Transform parent)
    {
        GameObject child = new GameObject(partName) { hideFlags = HideFlags.DontSave };
        child.transform.SetParent(parent, false);
        return child.transform;
    }

    protected (Transform transform, MaterialPropertyBlock block) CreateHologramPart(string partName, Mesh mesh, Transform parent)
    {
        MeshRenderer renderer = CreatePart(partName, mesh, parent, true);
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(block);
        _parts.Add((renderer, block));
        return (renderer.transform, block);
    }

    protected Transform CreateStructurePart(string partName, Mesh mesh, Transform parent)
    {
        return CreatePart(partName, mesh, parent, false).transform;
    }

    private MeshRenderer CreatePart(string partName, Mesh mesh, Transform parent, bool glow)
    {
        GameObject child = CreateGroup(partName, parent).gameObject;
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        if (mesh != _cube && mesh != _sphere)
        {
            _meshes.Add(mesh);
        }
        MeshRenderer renderer = child.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = glow ? _hologramMaterial : _structureMaterial;
        renderer.shadowCastingMode = glow ? ShadowCastingMode.Off : ShadowCastingMode.On;
        renderer.receiveShadows = !glow;
        return renderer;
    }

    protected static void Checker(MaterialPropertyBlock block, Color color, float columns, float rows, float body)
    {
        block.SetColor("_Color", color);
        block.SetVector("_CheckerScale", new Vector4(columns, rows, 0, 0));
        block.SetFloat("_CheckerAmount", 1);
        block.SetFloat("_BodyAlpha", body);
    }

    private void Clear()
    {
        _parts.Clear();
        if (Parts != null)
        {
            Release(Parts.gameObject);
            Parts = null;
        }
#if UNITY_EDITOR
        // 複製やUndoで一時階層だけ復元された場合も、表示を二重にしない。
        if (!Application.isPlaying)
        {
            string groupName = GetType().Name + "_Parts";
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                GameObject child = transform.GetChild(i).gameObject;
                if (child.hideFlags == HideFlags.DontSave && child.name == groupName)
                {
                    foreach (MeshFilter filter in child.GetComponentsInChildren<MeshFilter>(true))
                    {
                        Mesh mesh = filter.sharedMesh;
                        if (mesh != null && mesh != Cube && mesh != Sphere && !UnityEditor.EditorUtility.IsPersistent(mesh))
                        {
                            _meshes.Add(mesh);
                        }
                    }
                    Release(child);
                }
            }
        }
#endif
        foreach (Mesh mesh in _meshes)
        {
            Release(mesh);
        }
        _meshes.Clear();
    }

    private static void Release(Object item)
    {
        if (Application.isPlaying)
        {
            Destroy(item);
        }
        else
        {
            DestroyImmediate(item);
        }
    }
}
