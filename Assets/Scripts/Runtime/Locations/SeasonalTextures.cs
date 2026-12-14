using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The same sheet in another season. The map prefabs are baked with the spring tilesheets and the
/// resource spawner holds the spring tree sheets; the other seasons' textures are listed in
/// MapDoorCatalog.seasonalTextures so they can be found by name at run time.
/// </summary>
internal static class SeasonalTextures
{
    internal static readonly string[] Seasons = { "spring", "summer", "fall", "winter" };
    private static Dictionary<string, Texture2D> byName;

    /// <summary>Season index of the current game day (0 spring .. 3 winter).</summary>
    internal static int CurrentSeason =>
        Mathf.Clamp(FarmDayClock.Instance != null ? FarmDayClock.Instance.SeasonIndex : 0, 0, 3);

    internal static Texture2D Find(string name)
    {
        if (byName == null)
        {
            byName = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
            var catalog = Resources.Load<MapDoorCatalog>("MapDoorCatalog");
            if (catalog != null && catalog.seasonalTextures != null)
                foreach (Texture2D texture in catalog.seasonalTextures)
                    if (texture != null) byName[texture.name] = texture;
        }
        return name != null && byName.TryGetValue(name, out Texture2D found) ? found : null;
    }

    /// <summary>Index of the "spring_"/"summer_"/"fall_"/"winter_" prefix of a sheet name, or -1.</summary>
    internal static int PrefixSeason(string name, out string rest)
    {
        rest = name;
        if (string.IsNullOrEmpty(name)) return -1;
        for (int i = 0; i < Seasons.Length; i++)
        {
            string prefix = Seasons[i] + "_";
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                rest = name.Substring(prefix.Length);
                return i;
            }
        }
        return -1;
    }

    /// <summary>The sheet name with a spring prefix, so per-sheet tile data matches every season.</summary>
    internal static string SpringName(string name) =>
        PrefixSeason(name, out string rest) > 0 ? "spring_" + rest : name;

    /// <summary>GameLocation.GetSeasonalTilesheetName: "spring_town" becomes "winter_town" in winter.</summary>
    internal static Texture2D TileSheet(Texture2D sheet, int season)
    {
        if (sheet == null || season < 0 || season > 3) return sheet;
        int current = PrefixSeason(sheet.name, out string rest);
        if (current < 0 || current == season) return sheet;
        return Find(Seasons[season] + "_" + rest) ?? sheet;
    }

    /// <summary>
    /// Tree.loadTexture: "TerrainFeatures\\tree{type}_{season}", where a pine (tree3) has no summer
    /// sheet and keeps its spring look.
    /// </summary>
    internal static Texture2D TreeSheet(Texture2D sheet, int season)
    {
        if (sheet == null || season < 0 || season > 3) return sheet;
        string name = sheet.name;
        int cut = name.LastIndexOf('_');
        if (cut <= 0) return sheet;
        string kind = name.Substring(0, cut);
        if (Array.IndexOf(Seasons, name.Substring(cut + 1).ToLowerInvariant()) < 0) return sheet;
        string wantedSeason = kind == "tree3" && season == 1 ? "spring" : Seasons[season];
        string wanted = kind + "_" + wantedSeason;
        return string.Equals(wanted, name, StringComparison.OrdinalIgnoreCase) ? sheet : Find(wanted) ?? sheet;
    }

    /// <summary>The same rectangle cut from another sheet of the same layout (shared sprite cache).</summary>
    internal static Sprite Remap(Sprite source, Texture2D target)
    {
        if (source == null || target == null || source.texture == target) return source;
        Rect rect = source.rect;
        return AtlasSprites.Get(target, rect, new Vector2(source.pivot.x / rect.width, source.pivot.y / rect.height),
            source.pixelsPerUnit) ?? source;
    }
}
