using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// A change to a map's tiles that the game makes when something was built or broken: GameLocation.ApplyMapOverride with a
/// piece of another map, setMapTileIndex and removeTile. It remembers the tiles it replaced, so it can be taken back.
/// </summary>
internal sealed class MapOverride
{
    private struct Change
    {
        public Tilemap Layer;
        public Vector3Int Cell;
        public TileBase Tile;
        public Matrix4x4 Matrix;
        public Color Color;
    }

    private static readonly Dictionary<string, GameObject> Pieces = new(StringComparer.OrdinalIgnoreCase);
    private static GameObject shelf;

    private readonly GameLocation location;
    private readonly Tilemap collision;
    private readonly List<Change> replaced = new();

    internal MapOverride(GameLocation map)
    {
        location = map;
        collision = Layer("MapCollision");
    }

    internal Tilemap Layer(string name) => location.transform.Find(name)?.GetComponent<Tilemap>();

    /// <summary>A copy of a map prefab that never wakes up, to read tiles from.</summary>
    internal static GameObject Piece(string mapName)
    {
        if (Pieces.TryGetValue(mapName, out var known) && known != null) return known;
        GameObject prefab = LocationManager.Instance?.FindMapPrefab(mapName);
        if (prefab == null)
        {
            Debug.LogWarning("[MapOverride] Missing " + mapName + " prefab.");
            return null;
        }
        if (shelf == null)
        {
            shelf = new GameObject("Map pieces");
            shelf.SetActive(false);
        }
        return Pieces[mapName] = UnityEngine.Object.Instantiate(prefab, shelf.transform, false);
    }

    /// <summary>
    /// ApplyMapOverride: from the first layer of the piece that has a tile at a place on, all its layers replace the map's
    /// there, also with nothing.
    /// </summary>
    internal void Apply(string mapName, RectInt? source = null, Vector2Int? destination = null)
    {
        GameObject piece = Piece(mapName);
        if (piece == null) return;
        var from = new List<Tilemap>();
        foreach (Transform child in piece.transform)
            if (child.TryGetComponent(out Tilemap layer) && child.name != "MapCollision" && !child.name.StartsWith("Paths", StringComparison.Ordinal))
                from.Add(layer);
        var blocks = piece.transform.Find("MapCollision")?.GetComponent<Tilemap>();
        RectInt area = source ?? Bounds(from);
        Vector2Int shift = destination.HasValue ? destination.Value - area.position : Vector2Int.zero;
        for (int x = area.xMin; x < area.xMax; x++)
            for (int y = area.yMin; y < area.yMax; y++)
            {
                bool covers = false;
                foreach (Tilemap layer in from)
                {
                    TileBase tile = layer.GetTile(Cell(x, y));
                    if (tile == null && !covers) continue;
                    covers = true;
                    if (Layer(layer.name) is not { } target) continue;
                    Put(target, x + shift.x, y + shift.y, SeasonalMapView.ForLayer(target, tile));
                    if (tile == null) continue;
                    target.SetTransformMatrix(Cell(x + shift.x, y + shift.y), layer.GetTransformMatrix(Cell(x, y)));
                }
                if (covers && blocks != null) Block(x + shift.x, y + shift.y, blocks.HasTile(Cell(x, y)));
            }
        Refresh();
    }

    private static RectInt Bounds(List<Tilemap> layers)
    {
        var area = new RectInt();
        foreach (Tilemap layer in layers)
        {
            BoundsInt cells = layer.cellBounds;
            area.xMax = Mathf.Max(area.xMax, cells.xMax);
            area.yMax = Mathf.Max(area.yMax, 1 - cells.yMin);
        }
        return area;
    }

    /// <summary>
    /// setMapTileIndex: another tile of the sheet already used at the place, or by the nearest tile of the layer. A
    /// Buildings tile blocks the way.
    /// </summary>
    internal void Set(string layerName, int x, int y, int index, Func<TileBase, bool> sheet = null)
    {
        if (Layer(layerName) is not { } layer || Reference(layer, x, y, sheet) is not { } reference) return;
        TileBase tile = MapLightingData.TileFromSameSheet(reference, index);
        if (tile == null) return;
        Put(layer, x, y, tile);
        if (layerName == "Buildings") Block(x, y, true);
    }

    private static TileBase Reference(Tilemap layer, int x, int y, Func<TileBase, bool> sheet)
    {
        for (int reach = 0; reach < 200; reach++)
            for (int dx = -reach; dx <= reach; dx++)
                for (int dy = -reach; dy <= reach; dy += Mathf.Abs(dx) == reach || reach == 0 ? 1 : 2 * reach)
                    if (layer.GetTile(Cell(x + dx, y + dy)) is { } tile && (sheet == null || sheet(tile))) return tile;
        return null;
    }

    /// <summary>TileIndex += offset for the tiles of a sheet above an index (Town's repaired and broken fronts).</summary>
    internal void Shift(string layerName, int x, int y, int offset, int above, Func<TileBase, bool> sheet)
    {
        if (Layer(layerName) is not { } layer || layer.GetTile(Cell(x, y)) is not Tile tile || !sheet(tile)) return;
        int index = TileSpriteIndex.Get(tile.sprite);
        if (index <= above || MapLightingData.TileFromSameSheet(tile, index + offset) is not { } moved) return;
        Matrix4x4 turned = layer.GetTransformMatrix(Cell(x, y));
        Put(layer, x, y, moved);
        layer.SetTileFlags(Cell(x, y), TileFlags.None);
        layer.SetTransformMatrix(Cell(x, y), turned);
    }

    /// <summary>The tile's index in its sheet; -1 for none.</summary>
    internal int IndexAt(string layerName, int x, int y) =>
        Layer(layerName) is { } layer && layer.GetSprite(Cell(x, y)) is { } sprite ? TileSpriteIndex.Get(sprite) : -1;

    /// <summary>Something else than a tile stands in the way there.</summary>
    internal void BlockWay(int x, int y) => Block(x, y, true);

    /// <summary>removeTile; without its Buildings tile a place is free.</summary>
    internal void Remove(string layerName, int x, int y)
    {
        if (Layer(layerName) is not { } layer || !layer.HasTile(Cell(x, y))) return;
        Put(layer, x, y, null);
        if (layerName == "Buildings") Block(x, y, false);
    }

    /// <summary>Call after the last change: the map's collision takes its new shape.</summary>
    internal void Refresh()
    {
        if (collision == null) return;
        collision.GetComponent<TilemapCollider2D>()?.ProcessTilemapChanges();
        collision.GetComponent<CompositeCollider2D>()?.GenerateGeometry();
    }

    internal void TakeBack()
    {
        for (int i = replaced.Count - 1; i >= 0; i--)
        {
            Change change = replaced[i];
            if (change.Layer == null) continue;
            change.Layer.SetTile(change.Cell, change.Tile);
            if (change.Tile == null) continue;
            change.Layer.SetTransformMatrix(change.Cell, change.Matrix);
            change.Layer.SetColor(change.Cell, change.Color);
        }
        replaced.Clear();
        Refresh();
    }

    /// <summary>The town's own sheet, in any season.</summary>
    internal static bool IsTown(TileBase tile) => IsSheet(tile, "town");
    internal static bool IsOutdoors(TileBase tile) => IsSheet(tile, "outdoorsTileSheet");

    private static bool IsSheet(TileBase tile, string name)
    {
        if (tile is not Tile { sprite: { texture: { } texture } }) return false;
        SeasonalTextures.PrefixSeason(texture.name, out string rest);
        return string.Equals(rest, name, StringComparison.OrdinalIgnoreCase);
    }

    private void Block(int x, int y, bool blocked)
    {
        if (collision == null || collision.HasTile(Cell(x, y)) == blocked) return;
        TileBase solid = null;
        if (blocked)
            foreach (Vector3Int cell in collision.cellBounds.allPositionsWithin)
                if ((solid = collision.GetTile(cell)) != null) break;
        Put(collision, x, y, solid);
    }

    private void Put(Tilemap layer, int x, int y, TileBase tile)
    {
        Vector3Int cell = Cell(x, y);
        TileBase old = layer.GetTile(cell);
        replaced.Add(new Change
        {
            Layer = layer, Cell = cell, Tile = old, Matrix = old != null ? layer.GetTransformMatrix(cell) : Matrix4x4.identity,
            Color = old != null ? layer.GetColor(cell) : Color.white
        });
        layer.SetTile(cell, tile);
    }

    private static Vector3Int Cell(int x, int y) => new(x, -y, 0);
}
