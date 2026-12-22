using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

/// <summary>
/// The note the Junimos leave (CommunityCenter.addJunimoNote), in the Community Center's rooms and in the abandoned
/// JojaMart: tiles of the sheet the map is painted with, a light and the twinkles it appears with.
/// </summary>
internal sealed class JunimoNoteTile
{
    private readonly GameObject map;
    private readonly string prefix;
    private readonly Dictionary<int, Sprite> cut = new();
    private Texture2D sheet;
    private Vector2Int topLeft;
    private int size = 16;
    private float pixelsPerUnit = 16f;
    private bool searched;

    internal JunimoNoteTile(GameObject paintedMap, string sheetPrefix = "townInterior_")
    {
        map = paintedMap;
        prefix = sheetPrefix;
    }

    internal void Dispose()
    {
        foreach (var sprite in cut.Values) if (sprite != null) UnityEngine.Object.Destroy(sprite);
        cut.Clear();
    }

    /// <summary>One tile of the sheet, or null when the map does not use it.</summary>
    internal Sprite Sprite(int index)
    {
        if (cut.TryGetValue(index, out var cached)) return cached;
        if (!FindSheet()) return null;
        int columns = sheet.width / size;
        var rect = new Rect(topLeft.x + index % columns * size, topLeft.y - (index / columns + 1) * size, size, size);
        if (rect.x < 0 || rect.y < 0 || rect.xMax > sheet.width || rect.yMax > sheet.height) return null;
        var sprite = UnityEngine.Sprite.Create(sheet, rect, new Vector2(0.5f, 0.5f), pixelsPerUnit, 0, SpriteMeshType.FullRect);
        sprite.name = prefix + index;
        cut[index] = sprite;
        return sprite;
    }

    private bool FindSheet()
    {
        if (sheet != null) return true;
        if (searched || map == null) return false;
        searched = true;
        foreach (var tilemap in map.GetComponentsInChildren<Tilemap>(true))
        {
            var used = new Sprite[tilemap.GetUsedSpritesCount()];
            tilemap.GetUsedSpritesNonAlloc(used);
            foreach (var sprite in used)
            {
                if (sprite == null || sprite.packed || !sprite.name.StartsWith(prefix, StringComparison.Ordinal) ||
                    !int.TryParse(sprite.name.Substring(prefix.Length), out int index)) continue;
                Rect rect = sprite.textureRect;
                size = Mathf.RoundToInt(rect.width);
                int columns = sprite.texture.width / size;
                sheet = sprite.texture;
                pixelsPerUnit = sprite.pixelsPerUnit;
                // Pixel x of column 0 and pixel y of the top edge of row 0 (texture y grows upward).
                topLeft = new Vector2Int(Mathf.RoundToInt(rect.x) - index % columns * size,
                    Mathf.RoundToInt(rect.yMax) + index / columns * size);
                return true;
            }
        }
        Debug.LogWarning("[JunimoNoteTile] " + prefix + " sheet not found; the picture is hidden.");
        return false;
    }

    /// <summary>LightSource(4, the tile's corner, 1); its strength follows WorldLightingController.AmbientDarkness.</summary>
    internal static Light2D AddLight(Transform note)
    {
        var light = WorldLightingController.CreateFurnitureLight(note, "Note light", new Color(1f, 0.8f, 0.55f), MapLightingData.LightRadius(4));
        light.transform.localPosition = new Vector3(-0.5f, 0.5f, 0f);
        return light;
    }

    /// <summary>Four twinkles of row 6 one after the other, drifting right.</summary>
    internal static void Twinkle(GameLocation location, Vector2Int tile)
    {
        (Vector2 Shift, float Scale)[] twinkles = { (Vector2.zero, 1f), (new(-12f, -12f), 0.75f), (new(-12f, 12f), 1f), (Vector2.zero, 0.75f) };
        for (int i = 0; i < twinkles.Length; i++)
        {
            var twinkle = WorldSprite.AddRow(location, 6, (Vector2)tile * 64f + twinkles[i].Shift);
            if (twinkle == null) return;
            twinkle.Scale = twinkles[i].Scale;
            twinkle.FrameMs = twinkle.DelayMs = 50f;
            twinkle.DelayMs *= i;
            twinkle.Motion = new Vector2(1f, 0f);
            twinkle.Acceleration = new Vector2(-0.005f, 0f);
        }
    }
}
