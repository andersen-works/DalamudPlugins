namespace BlueMagicLover.Data;

/// <summary>マップ上の座標（X:16.0 Y:15.0 のような値）とワールド座標の変換。</summary>
public static class MapMath
{
    /// <param name="coordinate">マップ上の座標。</param>
    /// <param name="sizeFactor">Map シートの SizeFactor。</param>
    /// <param name="offset">Map シートの OffsetX または OffsetY。</param>
    public static float ToWorld(float coordinate, ushort sizeFactor, short offset)
    {
        var scale = sizeFactor / 100f;
        return (((coordinate - 1f) * scale / 41f * 2048f) - 1024f) / scale - offset;
    }

    public static float ToMap(float world, ushort sizeFactor, short offset)
    {
        var scale = sizeFactor / 100f;
        return (41f / scale * (((world + offset) * scale) + 1024f) / 2048f) + 1f;
    }
}
