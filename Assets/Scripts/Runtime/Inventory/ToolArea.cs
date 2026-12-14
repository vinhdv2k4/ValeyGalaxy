using System.Collections.Generic;
using UnityEngine;

/// <summary>Charged Hoe and Watering Can rules. Tiles use map coordinates (y grows downward).</summary>
internal static class ToolArea
{
    internal const float HoldPerPowerLevelSeconds = 0.6f;

    /// <summary>Facing direction: 0 up, 1 right, 2 down, 3 left.</summary>
    internal static int FacingDirection(Vector2 facing)
    {
        if (facing.sqrMagnitude < 0.0001f) return 2;
        if (Mathf.Abs(facing.x) > Mathf.Abs(facing.y)) return facing.x > 0f ? 1 : 3;
        return facing.y > 0f ? 0 : 2;
    }

    /// <summary>Power 0: the target tile; 1: three in a line; 2: five; 3: a 3x3 square; 4: 6x3.</summary>
    internal static List<Vector2Int> TilesAffected(Vector2Int origin, int toolPower, int direction)
    {
        int power = toolPower + 1;
        var tiles = new List<Vector2Int> { origin };
        Vector2Int forward = direction switch
        {
            0 => new Vector2Int(0, -1),
            1 => new Vector2Int(1, 0),
            2 => new Vector2Int(0, 1),
            _ => new Vector2Int(-1, 0)
        };
        Vector2Int side = direction is 0 or 2 ? new Vector2Int(1, 0) : new Vector2Int(0, 1);
        if (power >= 2)
        {
            tiles.Add(origin + forward);
            tiles.Add(origin + forward * 2);
        }
        if (power >= 3)
        {
            tiles.Add(origin + forward * 3);
            tiles.Add(origin + forward * 4);
        }
        if (power >= 4)
        {
            tiles.RemoveAt(tiles.Count - 1);
            tiles.RemoveAt(tiles.Count - 1);
            foreach (Vector2Int offset in new[] { side, -side })
            {
                tiles.Add(origin + offset + forward * 2);
                tiles.Add(origin + offset + forward);
                tiles.Add(origin + offset);
            }
        }
        if (power >= 5)
            for (int i = tiles.Count - 1; i >= 0; i--)
                tiles.Add(tiles[i] + forward * 3);
        return tiles;
    }

    /// <summary>Watering can capacity per upgrade level.</summary>
    internal static int WaterCapacity(int upgradeLevel) => 40 + 15 * Mathf.Clamp(upgradeLevel, 0, 4);

    /// <summary>Stamina for a Watering Can use: 2 * (power + 1) (the hoe always pays power 0).</summary>
    internal static int StaminaCost(int toolPower) => 2 * (toolPower + 1);

    // MeleeWeapon.getAreaOfEffect offsets (x, y, extra width, extra height) for each swing frame
    // (currentAnimationIndex 0-5), by facing 0 up, 1 right, 2 down, 3 left. Swords, clubs, scythes.
    private static readonly int[][,] SwingFrames =
    {
        new[,] { { -60, -12, 0, 0 }, { -48, -56, 0, 32 }, { -12, -68, 0, 48 }, { 40, -60, 0, 48 }, { 56, -32, 0, 32 }, { 76, -32, 0, 0 } },
        new[,] { { -44, -84, 0, 0 }, { 4, -44, 0, 0 }, { 12, -4, 0, 0 }, { 12, 37, 0, 0 }, { -28, 60, 0, 0 }, { -60, 72, 0, 0 } },
        new[,] { { 72, -92, 0, 0 }, { 56, -32, 0, 0 }, { 40, -28, 0, 0 }, { -12, -8, 0, 0 }, { -80, -24, 32, 0 }, { -68, -44, 0, 0 } },
        new[,] { { 56, -76, 0, 0 }, { -8, -56, 0, 0 }, { -16, -4, 0, 0 }, { 0, 37, 0, 0 }, { 24, 60, 0, 0 }, { 64, 64, 0, 0 } }
    };

    /// <summary>
    /// The map tiles a melee swing reaches: Farmer.showSwordSwipe runs MeleeWeapon.DoDamage on each
    /// of the six swing frames, and DoDamage hits the tiles on the corners, edge midpoints and centre
    /// of that frame's getAreaOfEffect rectangle (Utility.getListOfTileLocationsForBordersOfNonTileRectangle).
    /// A dagger stabs one rectangle. The farmer's bounding box (48x32 px) is centred on
    /// <paramref name="standing"/>; the tool location is 48 px beyond it (GetToolLocation, no click).
    /// </summary>
    internal static HashSet<Vector2Int> MeleeSwingTiles(Vector2 standing, int direction, bool dagger)
    {
        // Map pixels, y down: tile row y spans world y from -y to 1 - y. Our standing point is the
        // middle of the tile, the original's (getStandingY) 16 px from its top.
        int sx = Mathf.FloorToInt(standing.x * 64f), sy = Mathf.FloorToInt((1f - standing.y) * 64f) - 16;
        int boxX = sx - 24, boxY = sy - 16, boxW = 48, boxH = 32;
        int x = direction == 1 ? boxX + boxW + 48 : direction == 3 ? boxX - 48 : boxX + boxW / 2;
        int y = direction == 0 ? boxY - 48 : direction == 2 ? boxY + boxH + 48 : boxY + boxH / 2;
        var tiles = new HashSet<Vector2Int>();
        if (dagger)
        {
            const int length = 74, depth = 48, reach = 42, shift = -32;
            RectInt stab = direction switch
            {
                0 => new RectInt(x - length / 2 + 20, boxY - depth - reach - 16, length / 2 + 20, depth + reach + 16),
                1 => new RectInt(boxX + boxW - 4, y - depth / 2 + shift, depth + 16, length),
                2 => new RectInt(x - length / 2 + 12, boxY + boxH - 8, length - 21, depth),
                _ => new RectInt(boxX - depth - 12, y - depth / 2 + shift, depth + 16, length)
            };
            AddBorderTiles(tiles, stab);
            return tiles;
        }
        for (int frame = 0; frame < 6; frame++)
        {
            RectInt area = direction switch
            {
                0 => new RectInt(x - 32, boxY - 64, 64, 64),
                1 => new RectInt(boxX + boxW, y - 32 - 32, 64, 64),
                2 => new RectInt(x - 32, boxY + boxH, 64, 64),
                _ => new RectInt(boxX - 64, y - 32 - 32, 64, 64)
            };
            int[,] offsets = SwingFrames[direction];
            area.x += offsets[frame, 0];
            area.y += offsets[frame, 1];
            area.width += offsets[frame, 2];
            area.height += offsets[frame, 3];
            AddBorderTiles(tiles, area);
        }
        return tiles;
    }

    private static void AddBorderTiles(HashSet<Vector2Int> tiles, RectInt r)
    {
        int left = r.x, top = r.y, right = r.x + r.width, bottom = r.y + r.height;
        int centerX = r.x + r.width / 2, centerY = r.y + r.height / 2;
        foreach (int px in new[] { left, right, centerX })
            foreach (int py in new[] { top, bottom, centerY })
                tiles.Add(new Vector2Int(Mathf.FloorToInt(px / 64f), Mathf.FloorToInt(py / 64f)));
    }
}
