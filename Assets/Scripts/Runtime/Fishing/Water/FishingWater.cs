using UnityEngine;

/// <summary>The water tiles of a map, in map tile coordinates (x right, y down).</summary>
internal interface IFishingWaterMap
{
    int Width { get; }
    int Height { get; }
    bool IsWater(int x, int y);
}

/// <summary>Water measurements shared by casting, fish splash spots and treasure chests.</summary>
internal static class FishingWater
{
    /// <summary>
    /// FishingRod.distanceToLand: rings of 3x3, 5x5 ... 11x11 tiles around the spot are searched
    /// for land; the result is how far out the spot is (0-5), quirks included.
    /// </summary>
    internal static int DistanceToLand(IFishingWaterMap map, int x, int y)
    {
        int left = x - 1, top = y - 1, size = 3, distance = 1;
        bool found = false;
        while (!found && size <= 11)
        {
            for (int i = 0; i < size && !found; i++)
                found = IsLand(map, left + i, top) || IsLand(map, left + i, top + size - 1) ||
                        IsLand(map, left, top + i) || IsLand(map, left + size - 1, top + i);
            if (found) distance = size / 2;
            left--; top--; size += 2;
        }
        if (size > 11) distance = 6;
        return distance - 1;
    }

    private static bool IsLand(IFishingWaterMap map, int x, int y) =>
        x >= 0 && y >= 0 && x < map.Width && y < map.Height && !map.IsWater(x, y);
}

/// <summary>
/// The current location's water mask, with the conversions between its tiles and world space
/// (one tile is one world unit; map row y is cell row -y on the "Back" tilemap).
/// </summary>
internal sealed class LocationWaterMap : IFishingWaterMap
{
    private readonly MapWaterMask mask;
    private readonly UnityEngine.Tilemaps.Tilemap back;

    private LocationWaterMap(GameLocation location, MapWaterMask mask, UnityEngine.Tilemaps.Tilemap back)
    {
        Location = location;
        this.mask = mask;
        this.back = back;
    }

    public GameLocation Location { get; }
    public int Width => mask.width;
    public int Height => mask.height;
    public bool IsWater(int x, int y) => mask.Contains(x, y);

    internal static LocationWaterMap For(GameLocation location)
    {
        if (location == null || location.WaterMask == null) return null;
        foreach (var tilemap in location.GetComponentsInChildren<UnityEngine.Tilemaps.Tilemap>(true))
            if (tilemap.name == "Back") return new LocationWaterMap(location, location.WaterMask, tilemap);
        return null;
    }

    internal Vector3 TileCenter(Vector2Int tile) => back.GetCellCenterWorld(new Vector3Int(tile.x, -tile.y, 0));

    internal Vector2Int TileAt(Vector3 world)
    {
        Vector3Int cell = back.WorldToCell(world);
        return new Vector2Int(cell.x, -cell.y);
    }

    /// <summary>How far from shore the bobber floats (FishingRod.clearWaterDistance).</summary>
    internal int ClearWaterDistance(Vector3 bobber)
    {
        Vector2Int tile = TileAt(bobber);
        return Mathf.Clamp(FishingWater.DistanceToLand(this, tile.x, tile.y), 0, 5);
    }
}
