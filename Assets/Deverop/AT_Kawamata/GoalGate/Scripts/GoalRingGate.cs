// ゲートのルートに付け、金の光輪と流れるチェッカー、回転する外周灯を作る。
using UnityEngine;

public class GoalRingGate : GoalGateVisualBase
{
    protected override float DefaultScale => 1.08f;

    [Header("光輪")]
    [ColorUsage(false, true)]
    [Tooltip("主リングの発光色")]
    [SerializeField] private Color _gold = new Color(3, 2.1f, .6f);
    [Min(.01f)]
    [Tooltip("管の半径（m）")]
    [SerializeField] private float _tube = 1.2f;
    [Range(0, 1)]
    [Tooltip("正面から見た明るさ")]
    [SerializeField] private float _fresnelMin = .42f;
    [Tooltip("チェッカーの内側までの距離（m）")]
    [SerializeField] private float _inset = 3;
    [Tooltip("チェッカーの外側までの距離（m）")]
    [SerializeField] private float _gap = .8f;
    [Tooltip("円周方向のマス数")]
    [SerializeField] private int _columns = 64;
    [Tooltip("毎秒流れる周数")]
    [SerializeField] private float _scroll = .012f;
    [Range(0, 1)]
    [Tooltip("帯が背景を隠す濃さ")]
    [SerializeField] private float _body = .92f;

    [Header("外周灯")]
    [ColorUsage(false, true)]
    [Tooltip("外周灯の発光色")]
    [SerializeField] private Color _platinum = new Color(2, 1.85f, 1.5f);
    [Range(1, 128)]
    [Tooltip("外周灯の数")]
    [SerializeField] private int _count = 24;
    [Tooltip("主リングからの距離（m）")]
    [SerializeField] private float _spacing = 3;
    [Tooltip("外周灯の寸法（m）")]
    [SerializeField] private Vector3 _size = new Vector3(5, .65f, .8f);
    [Tooltip("回転速度（度毎秒）")]
    [SerializeField] private float _rotationSpeed = 10;
    [Range(0, 1)]
    [Tooltip("明滅の強さ")]
    [SerializeField] private float _blink = .55f;

    private Transform _outer;

    protected override void BuildParts(float radius)
    {
        var ring = CreateHologramPart("主リング", GoalGateMeshUtility.Torus(radius, _tube, 128), Parts);
        ring.block.SetColor("_Color", _gold);
        ring.block.SetFloat("_FresnelMin", _fresnelMin);
        ring.block.SetFloat("_FresnelPower", 2);

        Mesh band = GoalGateMeshUtility.Annulus(Mathf.Max(0, radius - _inset), Mathf.Max(.01f, radius - _gap), 128);
        var checker = CreateHologramPart("チェッカー", band, Parts);
        Checker(checker.block, Color.white, _columns, 2, _body);
        checker.block.SetVector("_ScrollSpeed", new Vector4(_scroll, 0, 0, 0));

        _outer = CreateGroup("外周", Parts);
        for (int i = 0; i < _count; i++)
        {
            float phase = (float)i / _count;
            var arc = CreateHologramPart($"外周灯{i}", Cube, _outer);
            arc.transform.localRotation = Quaternion.Euler(0, 0, phase * 360);
            arc.transform.localPosition = arc.transform.localRotation * Vector3.up * (radius + _spacing);
            arc.transform.localScale = _size;
            arc.block.SetColor("_Color", _platinum);
            arc.block.SetFloat("_BlinkAmount", _blink);
            arc.block.SetFloat("_Phase", phase);
        }
    }

    protected override void Animate(float deltaTime, GoalLightingState light)
    {
        _outer.Rotate(0, 0, deltaTime * _rotationSpeed);
    }
}
