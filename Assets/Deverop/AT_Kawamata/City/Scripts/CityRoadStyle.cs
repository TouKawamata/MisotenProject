using UnityEngine;

/// <summary>道路の断面、配色、発光と街路樹の設定を保持する。</summary>
[CreateAssetMenu(menuName = "City/Road Style")]
public sealed class CityRoadStyle : ScriptableObject
{
    [Header("環状道路の断面（m）")]
    [SerializeField, Min(1)] private float _ringRoadWidth = 36;
    [SerializeField, Min(0)] private float _ringSidewalkWidth = 6;
    [SerializeField, Min(1)] private int _ringLanesPerSide = 2;
    [SerializeField, Min(.1f)] private float _ringLaneWidth = 7;
    [SerializeField, Min(0)] private float _ringMedianWidth = 6;

    [Header("放射道路の断面（m）")]
    [SerializeField, Min(1)] private float _radialRoadWidth = 18;
    [SerializeField, Min(0)] private float _radialSidewalkWidth = 4;
    [SerializeField, Min(1)] private int _radialLanesPerSide = 1;
    [SerializeField, Min(.1f)] private float _radialLaneWidth = 7;
    [SerializeField, Min(0)] private float _radialMedianWidth = 2;

    [Header("舗装と区画線")]
    [SerializeField, Min(1)] private float _tileLength = 16;
    [SerializeField] private Color _asphalt = new Color32(53, 59, 66, 255);
    [SerializeField] private Color _laneLine = Color.white;
    [SerializeField] private Color _edgeLine = Color.white;
    [SerializeField] private Color _centerLine = new Color32(255, 202, 46, 255);
    [SerializeField] private Color _median = new Color32(53, 115, 62, 255);
    [SerializeField] private Color _sidewalk = new Color32(185, 194, 202, 255);
    [SerializeField] private Color _green = new Color32(90, 152, 76, 255);
    [SerializeField] private bool _hasPath;
    [SerializeField] private Color _pathColor = new Color32(221, 212, 174, 255);

    [Header("ビルの敷地")]
    [SerializeField] private bool _hasLots = true;
    [SerializeField] private Color _lot = new Color32(156, 163, 170, 255);

    [Header("発光")]
    [SerializeField, ColorUsage(false, true)] private Color _emissionColor = Color.white;
    [SerializeField, Min(0)] private float _emissionStrength = 0;
    [SerializeField] private bool _glowEdge;

    [Header("街路樹")]
    [SerializeField] private GameObject[] _trees = System.Array.Empty<GameObject>();
    [SerializeField, Min(0)] private int _rows = 1;
    [SerializeField, Min(1)] private float _spacing = 40;
    [Tooltip("歩道側からの各列の間隔（m）")]
    [SerializeField, Min(0.1f)] private float _rowInset = 6;

    [SerializeField, Min(0)] private float _parkSpacing = 30;
    public float ParkSpacing => _parkSpacing;

    public float TileLength => _tileLength;
    public Color Sidewalk => _sidewalk;
    public Color Green => _green;
    public bool HasPath => _hasPath;
    public Color PathColor => _pathColor;
    public bool HasLots => _hasLots;
    public Color Lot => _lot;
    public Color EmissionColor => _emissionColor;
    public float EmissionStrength => _emissionStrength;
    public bool GlowEdge => _glowEdge;
    public GameObject[] Trees => _trees;
    public int Rows => _rows;
    public float Spacing => _spacing;
    public float RowInset => _rowInset;

    public CityRoadSection RingSection => new(_ringRoadWidth, _ringSidewalkWidth);
    public CityRoadPaint RingPaint => new(_ringRoadWidth, _ringLanesPerSide, _ringLaneWidth, _ringMedianWidth,
        _asphalt, _laneLine, _edgeLine, _centerLine, _median);

    public CityRoadSection RadialSection => new(_radialRoadWidth, _radialSidewalkWidth);
    public CityRoadPaint RadialPaint => new(_radialRoadWidth, _radialLanesPerSide, _radialLaneWidth, _radialMedianWidth,
        _asphalt, _laneLine, _edgeLine, _centerLine, _median);

    // 新規スタイルの初期化にのみ使用する。
    public void Initialize(GameObject[] trees, bool neon, bool green)
    {
        _trees = trees;
        if (neon)
        {
            _asphalt = new Color32(10, 12, 22, 255);
            _sidewalk = new Color32(38, 42, 55, 255);
            _lot = new Color32(26, 29, 40, 255);
            _green = new Color32(19, 58, 47, 255);
            _median = _asphalt;
            _laneLine = _centerLine = Color.cyan;
            _edgeLine = Color.magenta;
            _glowEdge = true;
            _emissionStrength = .8f;
            _rows = 0;
            _parkSpacing = 0;
        }
        if (green)
        {
            _ringRoadWidth = 34;
            _ringSidewalkWidth = 8;
            _ringLanesPerSide = 2;
            _ringMedianWidth = 4;
            _sidewalk = new Color32(209, 197, 169, 255);
            _lot = new Color32(183, 174, 152, 255);
            _centerLine = Color.white;
            _hasPath = true;
            _spacing = 15;
            _rows = 2;
            _parkSpacing = 20;
        }
    }
}
