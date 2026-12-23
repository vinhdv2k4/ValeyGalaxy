using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>An area the farmer holds (snapshot.landAreas): a rectangle of a farm map, shown as the map "Land_N".</summary>
[Serializable]
public sealed class OnlineLandArea
{
    public int slot, x, y, width, height;
    public string location, lotId, name, map, info;
}

/// <summary>
/// A land area as a map of its own: the picture of one of the farm maps with the lot fenced in. Only the ground inside the
/// fence is the farmer's (Resources/Data/LandTiles, the same file the server reads); the gate at the bottom leads home.
/// </summary>
internal sealed class LandAreaMap : MonoBehaviour
{
    /// <summary>Location name of a lot that is only being looked at from the TV.</summary>
    internal const string Preview = "LandPreview";
    private const char Soil = 'd', Floor = 'b', Gate = 'g', Water = 'w';
    private const string FenceArt = "Fence1";

    private static Dictionary<string, string[]> grounds;
    private OnlineLandArea area;

    internal OnlineLandArea Area => area;

    /// <summary>Builds the map of an area from the farm map it lies on; null when that map is missing.</summary>
    internal static GameLocation Create(LocationManager manager, string location, OnlineLandArea area)
    {
        GameObject prefab = area == null || Ground(area.lotId) == null ? null : manager.FindMapPrefab(area.map);
        if (prefab == null)
        {
            Debug.LogError($"[LandAreaMap] No map or ground for {location} ({area?.lotId}, {area?.map}).");
            return null;
        }
        GameObject instance = Instantiate(prefab);
        instance.name = location;
        if (!instance.TryGetComponent(out GameLocation map)) map = instance.AddComponent<GameLocation>();
        map.LocationName = location;
        map.ContentMapName = area.map;
        var land = instance.AddComponent<LandAreaMap>();
        land.area = area;
        land.Prepare(map);
        return map;
    }

    /// <summary>True when the loaded map still shows this lot (another account may hold another one in the same slot).</summary>
    internal static bool Shows(GameLocation map, OnlineLandArea area) =>
        area != null && map != null && map.TryGetComponent(out LandAreaMap land) && land.area.lotId == area.lotId;

    private static LandAreaMap Of(GameLocation map) =>
        map != null && map.TryGetComponent(out LandAreaMap land) ? land : null;

    /// <summary>Soil that can be hoed (map tile). Always true on a map that is no land area.</summary>
    internal static bool CanTill(GameLocation map, int x, int y) => Of(map) is not { } land || land.At(x, y) == Soil;

    /// <summary>Ground of the lot that may hold an object or a building.</summary>
    internal static bool CanBuild(GameLocation map, int x, int y) => Of(map) is not { } land || land.At(x, y) is Soil or Floor;

    /// <summary>The tile inside the gate, where the farmer arrives.</summary>
    internal static Vector2Int Arrival(OnlineLandArea area)
    {
        Vector2Int gate = GateOf(area);
        return new Vector2Int(gate.x, gate.y - 1);
    }

    internal static RectInt Bounds(OnlineLandArea area) => new(area.x, area.y, area.width, area.height);

    private char At(int x, int y) => At(area, x, y);

    private static char At(OnlineLandArea area, int x, int y)
    {
        string[] rows = Ground(area.lotId);
        x -= area.x;
        y -= area.y;
        return rows == null || x < 0 || y < 0 || y >= rows.Length || x >= rows[y].Length ? '.' : rows[y][x];
    }

    private static Vector2Int GateOf(OnlineLandArea area)
    {
        int bottom = area.y + area.height - 1;
        for (int x = area.x; x < area.x + area.width; x++)
            if (At(area, x, bottom) == Gate) return new Vector2Int(x, bottom);
        return new Vector2Int(area.x + area.width / 2, bottom);
    }

    private static string[] Ground(string lotId)
    {
        if (grounds == null)
        {
            grounds = new Dictionary<string, string[]>(StringComparer.Ordinal);
            string[] lines = (Resources.Load<TextAsset>("Data/LandTiles")?.text ?? "").Split('\n').Select(line => line.Trim('\r')).ToArray();
            for (int i = 0; i < lines.Length; i++)
            {
                if (!lines[i].StartsWith("@", StringComparison.Ordinal)) continue;
                string[] head = lines[i][1..].Split(' ');
                if (head.Length == 6 && int.TryParse(head[5], out int height))
                    grounds[head[0]] = lines.Skip(i + 1).Take(height).ToArray();
            }
        }
        return lotId != null && grounds.TryGetValue(lotId, out string[] rows) ? rows : null;
    }

    private void Prepare(GameLocation map)
    {
        // The farm map's own ways out and its spawn markers belong to the starter farm.
        map.ClearWarps();
        Transform oldWarps = map.transform.Find("Warps");
        if (oldWarps != null)
        {
            // Destroy waits for the end of the frame: out of the way now, so new triggers get a fresh parent.
            oldWarps.name = "Old Warps";
            oldWarps.gameObject.SetActive(false);
            Destroy(oldWarps.gameObject);
        }
        foreach (string layer in new[] { "Paths", "Paths_Obstacles", "Paths_Weeds" })
            foreach (Collider2D marker in map.transform.Find(layer)?.GetComponents<Collider2D>() ?? Array.Empty<Collider2D>())
                marker.enabled = false;

        Vector2Int gate = GateOf(area);
        map.AddWarp(new LocationWarp(gate.x, gate.y + 1, "Farm", 64, 15));
        map.EnsureWarpTriggers();
        DrawFence(map, gate);
    }

    private void DrawFence(GameLocation map, Vector2Int gate)
    {
        var root = new GameObject("Land Border").transform;
        root.SetParent(map.transform, false);
        int left = area.x - 1, right = area.x + area.width, top = area.y - 1, bottom = area.y + area.height;
        var tiles = new HashSet<Vector2Int>();
        for (int x = left; x <= right; x++)
        {
            tiles.Add(new Vector2Int(x, top));
            // The gate is a gap in the fence.
            if (x != gate.x) tiles.Add(new Vector2Int(x, bottom));
        }
        for (int y = top; y <= bottom; y++)
        {
            tiles.Add(new Vector2Int(left, y));
            tiles.Add(new Vector2Int(right, y));
        }
        Texture2D art = FarmRanchAssets.Instance?.fences?.FirstOrDefault(texture => texture != null && texture.name == FenceArt);
        if (art != null)
            foreach (Vector2Int tile in tiles)
                Post(map, root, art, tile, PlacedObjectsView.FencePiece(tiles.Contains(tile + Vector2Int.right),
                    tiles.Contains(tile + Vector2Int.left), tiles.Contains(tile + Vector2Int.up), tiles.Contains(tile + Vector2Int.down)));

        // Walls on the fence's own tiles; the gate opens into a pocket one tile deep, where the way home begins.
        Wall(map, root, left, top, right, top);
        Wall(map, root, left, top, left, bottom);
        Wall(map, root, right, top, right, bottom);
        Wall(map, root, left, bottom, gate.x - 1, bottom);
        Wall(map, root, gate.x + 1, bottom, right, bottom);
        Wall(map, root, gate.x, bottom + 1, gate.x, bottom + 1);
    }

    private static void Post(GameLocation map, Transform root, Texture2D art, Vector2Int tile, int piece)
    {
        Vector3 bottomLeft = map.TileCenter(tile.x, tile.y) + new Vector3(-0.5f, -0.5f, 0f);
        var post = new GameObject("Fence").AddComponent<SpriteRenderer>();
        post.transform.SetParent(root, false);
        post.transform.position = bottomLeft;
        post.sprite = AtlasSprites.FromTop(art, piece * 16 % art.width, piece * 16 / art.width * 32, 16, 32, Vector2.zero, 16f);
        post.sortingOrder = WorldSortOrder.GetOrder(bottomLeft.y + 0.5f);
    }

    /// <summary>A solid strip over the tiles from one corner to the other.</summary>
    private static void Wall(GameLocation map, Transform root, int fromX, int fromY, int toX, int toY)
    {
        if (toX < fromX || toY < fromY) return;
        Vector3 first = map.TileCenter(fromX, fromY), last = map.TileCenter(toX, toY);
        var wall = new GameObject("Border").AddComponent<BoxCollider2D>();
        wall.transform.SetParent(root, false);
        wall.transform.position = (first + last) * 0.5f;
        wall.size = new Vector2(toX - fromX + 0.98f, toY - fromY + 0.98f);
    }
}
