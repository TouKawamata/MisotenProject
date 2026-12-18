using UnityEngine;

/// <summary>地面の寸法と保存先。生成はエディタで行う。</summary>
public sealed class CityGroundGenerator : MonoBehaviour
{
    [Header("地面の形（m）")]
    [SerializeField, Min(1f)] private float _radius = 1150f;
    [SerializeField, Min(1f)] private float _tabWidth = 1400f;
    [Tooltip("中心から出っ張りの先端まで。半径以下なら円のみ")]
    [SerializeField, Min(1f)] private float _tabReach = 1600f;
    [SerializeField, Range(3, 65500)] private int _circleSegments = 256;
    [SerializeField, Min(10)] private float _maxEdge = 100;
    public float MaxEdge => _maxEdge;

    [Header("ビルの測定")]
    [SerializeField] private DonutCityGenerator _donutCity;
    [SerializeField, Min(0f)] private float _margin = 120f;

    [Header("出力")]
    [Tooltip("テクスチャ1枚の長さ（m）")]
    [SerializeField, Min(0.01f)] private float _uvTileSize = 2700f;
    [SerializeField] private string _meshAssetPath = "Assets/Deverop/AT_Kawamata/City/Generated/CityGround.asset";

    public float Radius => _radius;
    public float TabWidth => _tabWidth;
    public float TabReach => _tabReach;
    public int CircleSegments => _circleSegments;
    public DonutCityGenerator DonutCity => _donutCity;
    public float Margin => _margin;
    public float UvTileSize => _uvTileSize;
    public string MeshAssetPath => _meshAssetPath;
}
