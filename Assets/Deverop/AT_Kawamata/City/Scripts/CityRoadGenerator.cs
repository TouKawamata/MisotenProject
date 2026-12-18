using UnityEngine;

/// <summary>道路生成に使う街、地面、スタイルと出力先を指定する。</summary>
public sealed class CityRoadGenerator : MonoBehaviour
{
    [Header("配置")]
    [SerializeField] private DonutCityGenerator _donutCity;
    [SerializeField] private CityGroundGenerator _ground;
    [SerializeField] private CityRoadStyle _style;
    [Tooltip("放射道路ごとの終端半径（m）。0以下なら地面の縁まで")]
    [SerializeField] private float[] _radialEndOverrides = { 1090, 0, 0, 0, 0, 0, 0, 0 };
    [SerializeField] private int _seed = 1;

    [Header("ビルとの間隔と中心広場（m）")]
    [SerializeField, Min(0)] private float _buildingClearance = 12;
    [SerializeField] private Transform _tower;
    [SerializeField, Min(0)] private float _towerMargin = 10;
    [Tooltip("塔が未設定の場合の半径")]
    [SerializeField, Min(0)] private float _towerRadius = 80;
    [SerializeField, Min(0)] private float _plazaWidth = 20;

    public float BuildingClearance => _buildingClearance;
    public Transform Tower => _tower;
    public float TowerMargin => _towerMargin;
    public float TowerRadius => _towerRadius;
    public float PlazaWidth => _plazaWidth;

    [Header("出力")]
    [SerializeField] private string _containerName = "_GeneratedRoads";
    [SerializeField] private string _assetFolder = "Assets/Deverop/AT_Kawamata/City/Generated/Roads";

    public DonutCityGenerator DonutCity => _donutCity;
    public CityGroundGenerator Ground => _ground;
    public CityRoadStyle Style => _style;
    public float[] RadialEndOverrides => _radialEndOverrides;
    public int Seed => _seed;
    public string ContainerName => _containerName;
    public string AssetFolder => _assetFolder;
}
