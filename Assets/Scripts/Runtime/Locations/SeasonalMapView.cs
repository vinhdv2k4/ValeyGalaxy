using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// GameLocation.updateSeasonalTileSheets: an outdoor map (and the Summit) draws its "spring_"
/// tilesheets with the current season's sheets (snow in winter, orange leaves in fall...). The
/// Desert and the island maps keep their sheets. The map prefabs are baked with spring tiles, so
/// each map tile is swapped for a tile cut from the seasonal sheet at the same index. The swap
/// is re-checked twice a second so tiles other systems put back (lamps, bridge repairs, the
/// Community Center facade) follow the season too.
/// </summary>
public sealed class SeasonalMapView : MonoBehaviour
{
    private static readonly Dictionary<Tile, Tile> Originals = new();
    private static readonly Dictionary<(Tile, int), Tile> Clones = new();
    private Tilemap[] layers;
    private TileBase[] buffer = new TileBase[512];
    private int shownSeason = -1;
    private float nextCheck;

    internal static void Attach(GameLocation location)
    {
        if (location == null || !UsesSeasonalSheets(location) || location.GetComponent<SeasonalMapView>() != null)
            return;
        location.gameObject.AddComponent<SeasonalMapView>();
    }

    /// <summary>Summit always; otherwise outdoors except the Desert and Ginger Island.</summary>
    internal static bool UsesSeasonalSheets(GameLocation location)
    {
        string name = location.ContentMapName ?? location.LocationName;
        if (string.Equals(name, "Summit", StringComparison.OrdinalIgnoreCase)) return true;
        if (!location.IsOutdoors) return false;
        return !name.StartsWith("Desert", StringComparison.OrdinalIgnoreCase) &&
               !name.StartsWith("Island", StringComparison.OrdinalIgnoreCase);
    }

    private void OnEnable()
    {
        shownSeason = -1;
        nextCheck = 0f;
    }

    private void LateUpdate()
    {
        int season = SeasonalTextures.CurrentSeason;
        if (season == shownSeason && Time.unscaledTime < nextCheck) return;
        Apply(season);
    }

    private void Apply(int season)
    {
        shownSeason = season;
        nextCheck = Time.unscaledTime + 0.5f;
        layers ??= GetComponentsInChildren<Tilemap>(true);
        foreach (Tilemap layer in layers)
        {
            // Marker layers (Paths, festival Set-Up) are read by name and index, never drawn.
            if (layer == null || !layer.TryGetComponent(out TilemapRenderer renderer) || !renderer.enabled) continue;
            int count = layer.GetUsedTilesCount();
            if (count > buffer.Length) buffer = new TileBase[Mathf.NextPowerOfTwo(count)];
            count = layer.GetUsedTilesNonAlloc(buffer);
            for (int i = 0; i < count; i++)
            {
                TileBase used = buffer[i];
                TileBase wanted = ForSeason(used, season);
                if (wanted != null && wanted != used) layer.SwapTile(used, wanted);
            }
        }
    }

    /// <summary>The tile to put on a map layer: its seasonal copy when that map follows the seasons.</summary>
    internal static TileBase ForLayer(Tilemap layer, TileBase tile)
    {
        var view = layer != null ? layer.GetComponentInParent<SeasonalMapView>() : null;
        return view != null ? ForSeason(tile, SeasonalTextures.CurrentSeason) : tile;
    }

    /// <summary>The map tile a seasonal tile was cut for (the tile itself when it is not a copy).</summary>
    internal static TileBase Original(TileBase tile) =>
        tile is Tile copy && Originals.TryGetValue(copy, out Tile original) ? original : tile;

    /// <summary>The tile showing the same sheet index in the given season's sheet.</summary>
    internal static TileBase ForSeason(TileBase tile, int season)
    {
        if (tile is not Tile shown) return tile;
        Tile original = Originals.TryGetValue(shown, out Tile source) ? source : shown;
        Sprite sprite = original.sprite;
        if (sprite == null || sprite.texture == null) return tile;
        Texture2D sheet = SeasonalTextures.TileSheet(sprite.texture, season);
        if (sheet == null || sheet == sprite.texture) return original;
        if (Clones.TryGetValue((original, season), out Tile clone) && clone != null) return clone;

        Rect rect = sprite.rect;
        if (rect.xMax > sheet.width || rect.yMax > sheet.height) return original;
        var seasonal = Sprite.Create(sheet, rect, new Vector2(sprite.pivot.x / rect.width, sprite.pivot.y / rect.height),
            sprite.pixelsPerUnit, 0, SpriteMeshType.FullRect);
        // Same "<sheet>_<index>" naming as the imported slices (read by the town facade).
        seasonal.name = sheet.name + "_" + TileSpriteIndex.Get(sprite);
        clone = ScriptableObject.CreateInstance<Tile>();
        clone.name = original.name;
        clone.sprite = seasonal;
        clone.color = original.color;
        clone.transform = original.transform;
        clone.flags = original.flags;
        clone.colliderType = original.colliderType;
        clone.gameObject = original.gameObject;
        Clones[(original, season)] = clone;
        Originals[clone] = original;
        return clone;
    }
}
