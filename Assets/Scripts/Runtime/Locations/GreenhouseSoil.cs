/// <summary>
/// The Greenhouse's planting beds (shared by the Unity client and the server). Its crops and
/// tilled soil live beside the farm's, stored at the greenhouse tile shifted by <see cref="Offset"/>
/// on both axes: no farm map comes near that far, so the two never share a tile key.
/// Inside, crops grow in any season and the rain never reaches them.
/// </summary>
public static class GreenhouseSoil
{
    public const string Location = "Greenhouse";
    public const int Offset = 400;

    // Greenhouse.tbin: the dirt bed is 12x10 tiles (120 crops), inside its wooden border.
    public const int MinX = 4, MaxX = 15, MinY = 10, MaxY = 19;

    /// <summary>A greenhouse map tile that can be hoed and planted.</summary>
    public static bool IsBed(int x, int y) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;

    /// <summary>A stored crop or soil tile that belongs to the greenhouse.</summary>
    public static bool IsStored(int x, int y) => x >= Offset && y >= Offset;

    /// <summary>Greenhouse map tile → stored tile.</summary>
    public static int ToStoredX(int x) => x + Offset;
    public static int ToStoredY(int y) => y + Offset;

    /// <summary>Stored tile → greenhouse map tile.</summary>
    public static int ToMapX(int x) => x - Offset;
    public static int ToMapY(int y) => y - Offset;
}
