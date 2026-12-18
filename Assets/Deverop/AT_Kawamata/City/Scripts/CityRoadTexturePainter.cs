using UnityEngine;

public readonly struct CityRoadPaint
{
    public readonly float RoadWidth;
    public readonly int LanesPerSide;
    public readonly float LaneWidth;
    public readonly float MedianWidth;
    public readonly Color32 Asphalt;
    public readonly Color32 LaneLine;
    public readonly Color32 EdgeLine;
    public readonly Color32 CenterLine;
    public readonly Color32 Median;

    public CityRoadPaint(float roadWidth, int lanesPerSide, float laneWidth, float medianWidth, Color32 asphalt, Color32 laneLine, Color32 edgeLine, Color32 centerLine, Color32 median)
    {
        RoadWidth = roadWidth;
        LanesPerSide = lanesPerSide;
        LaneWidth = laneWidth;
        MedianWidth = medianWidth;
        Asphalt = asphalt;
        LaneLine = laneLine;
        EdgeLine = edgeLine;
        CenterLine = centerLine;
        Median = median;
    }
}

/// <summary>道路の配色と寸法から車線や中央分離帯の画素を生成する。</summary>
public static class CityRoadTexturePainter
{
    public static Color32[] PaintRoad(CityRoadPaint paint, int width, int height)
    {
        var pixels = new Color32[width * height];
        float half = paint.MedianWidth / 2;
        float edge = paint.LanesPerSide * paint.LaneWidth;
        float stroke = Mathf.Max(.125f, paint.RoadWidth / width * .51f);
        for (int x = 0; x < width; x++)
        {
            float d = Mathf.Abs((x + .5f) / width - .5f) * paint.RoadWidth - half;
            int lane = Mathf.RoundToInt(d / paint.LaneWidth);
            bool dash = lane > 0 && lane < paint.LanesPerSide && Mathf.Abs(d - lane * paint.LaneWidth) <= stroke;
            Color32 color = Mathf.Abs(d) <= stroke ? paint.CenterLine :
                d < 0 ? paint.Median : Mathf.Abs(d - edge) <= stroke ? paint.EdgeLine : paint.Asphalt;
            for (int y = 0; y < height; y++)
                pixels[y * width + x] = dash && y >= height / 2 ? paint.LaneLine : color;
        }
        return pixels;
    }

    public static Color32[] PaintSolid(Color32 color, int size) => PaintStripes(color, color, size, 1);

    public static Color32[] PaintStripes(Color32 a, Color32 b, int size, int stripes)
    {
        var pixels = new Color32[size * size];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = (i % size * stripes / size) % 2 == 0 ? a : b;
        return pixels;
    }
}
