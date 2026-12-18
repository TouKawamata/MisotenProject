// ゲートのルートに付け、薄いチェッカーの幕とレーサーの通過位置から広がる波紋を描く。
using System.Collections.Generic;
using UnityEngine;

public class GoalCheckerCurtain : GoalGateVisualBase
{
    protected override float DefaultScale => .98f;

    [Header("光の幕")]
    [Min(.1f)]
    [Tooltip("マスの一辺（m）")]
    [SerializeField] private float _cellSize = 3;
    [Range(0, 1)]
    [Tooltip("幕の不透明度")]
    [SerializeField] private float _opacity = .35f;
    [Range(0, 1)]
    [Tooltip("背景を隠す濃さ")]
    [SerializeField] private float _body = .2f;
    [Tooltip("消える距離（m）")]
    [SerializeField] private float _nearStart = 3;
    [Tooltip("完全に見える距離（m）")]
    [SerializeField] private float _nearEnd = 15;
    [Tooltip("縁の管の半径（m）")]
    [SerializeField] private float _tube = .6f;
    [ColorUsage(false, true)]
    [Tooltip("縁の発光色")]
    [SerializeField] private Color _platinum = new Color(2, 1.85f, 1.5f);

    [Header("波紋")]
    [ColorUsage(false, true)]
    [Tooltip("波紋の発光色")]
    [SerializeField] private Color _rippleColor = new Color(4, 2.8f, 1);
    [Tooltip("広がる速度（m毎秒）")]
    [SerializeField] private float _speed = 30;
    [Tooltip("光る帯の幅（m）")]
    [SerializeField] private float _width = 1.5f;
    [Min(.01f)]
    [Tooltip("消えるまでの秒数")]
    [SerializeField] private float _lifetime = 2;

    private readonly Vector4[] _ripples = new Vector4[8];
    private readonly Dictionary<Transform, Vector3> _previous = new Dictionary<Transform, Vector3>();
    private int _next;
    private float _radius;
    private RaceManager _race;
    private MaterialPropertyBlock _curtain;

    protected override void OnEnable()
    {
        _previous.Clear();
        if (Application.isPlaying)
        {
            _race = FindFirstObjectByType<RaceManager>();
        }
        base.OnEnable();
    }

    protected override void BuildParts(float radius)
    {
        _radius = radius;
        Mesh disc = GoalGateMeshUtility.Disc(radius, 128, 12, _cellSize);
        _curtain = CreateHologramPart("光の幕", disc, Parts).block;
        Checker(_curtain, Color.white, 1, 1, _body);
        _curtain.SetFloat("_Opacity", _opacity);
        _curtain.SetFloat("_NearFadeStart", _nearStart);
        _curtain.SetFloat("_NearFadeEnd", _nearEnd);
        _curtain.SetColor("_RippleColor", _rippleColor);
        _curtain.SetFloat("_RippleSpeed", _speed);
        _curtain.SetFloat("_RippleWidth", _width);
        _curtain.SetFloat("_RippleLifetime", _lifetime);
        var rim = CreateHologramPart("縁", GoalGateMeshUtility.Torus(radius, _tube, 128), Parts);
        rim.block.SetColor("_Color", _platinum);
    }

    protected override void Animate(float deltaTime, GoalLightingState light)
    {
        if (!Application.isPlaying)
        {
            return;
        }
        for (int i = 0; i < _ripples.Length; i++)
        {
            _ripples[i].z += deltaTime;
            if (_ripples[i].z >= _lifetime)
            {
                _ripples[i].w = 0;
            }
        }
        if (_race != null && _race.Racers != null)
        {
            foreach (IReadOnlyRacerData racer in _race.Racers)
            {
                Transform target = racer?.Transform;
                if (target == null)
                {
                    continue;
                }
                Vector3 current = transform.InverseTransformPoint(target.position);
                if (_previous.TryGetValue(target, out Vector3 last) && (last.z < 0) != (current.z < 0))
                {
                    // 高速で横切っても幕との交点に出す。
                    Vector2 hit = Vector3.Lerp(last, current, last.z / (last.z - current.z));
                    if (hit.sqrMagnitude <= _radius * _radius)
                    {
                        AddRipple(hit);
                    }
                }
                _previous[target] = current;
            }
        }
        _curtain.SetVectorArray("_GoalRipples", _ripples);
    }

    [ContextMenu("テスト：波紋を出す")]
    private void TestRipple()
    {
        if (Application.isPlaying)
        {
            AddRipple(Vector2.zero);
        }
    }

    private void AddRipple(Vector2 center)
    {
        _ripples[_next] = new Vector4(center.x, center.y, 0, 1);
        _next = (_next + 1) % _ripples.Length;
    }
}
