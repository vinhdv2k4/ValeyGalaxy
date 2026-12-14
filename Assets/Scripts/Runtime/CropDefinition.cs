using System.Collections.Generic;
using UnityEngine;

/// <summary>Crop data corresponding to a row in the Crop sprite sheet.</summary>
[CreateAssetMenu(fileName = "Crop", menuName = "Stardew/Farming/Crop Definition")]
public sealed class CropDefinition : ScriptableObject
{
    public ItemData harvestItem;
    [Tooltip("Days in each growth phase before the final, harvestable phase.")]
    public int[] phaseDays = { 1, 1, 1, 1 };
    [Min(0)] public int regrowDays;
    [Min(1)] public int minHarvest = 1;
    [Min(1)] public int maxHarvest = 1;
    [Range(0f, 0.9f)] public float extraCropChance;
    public bool requiresScythe;
    [Tooltip("Crop.raisedSeeds: a trellis crop the farmer cannot walk through.")]
    public bool raised;
    [Tooltip("Crop.tintColor choices of a programColored flower (drawn over the final phase).")]
    public Color32[] tintColors;

    [Header("Sprites from Content/TileSheets/crops.png")]
    public Texture2D cropAtlas;
    [Min(0)] public int spriteRow;

    [Header("Harvest icon from Content/Maps/springobjects.png")]
    public Texture2D objectAtlas;
    [Min(0)] public int harvestObjectIndex = -1;
    private readonly Dictionary<int, Sprite> phaseSprites = new();

    public int FinalPhase => phaseDays == null ? 0 : phaseDays.Length;
    public int TotalGrowthDays
    {
        get
        {
            int total = 0;
            if (phaseDays != null)
                foreach (int days in phaseDays) total += Mathf.Max(0, days);
            return total;
        }
    }

    /// <summary>
    /// The phases the crop grows on when Speed-Gro or Agriculturist shortened it to
    /// <paramref name="daysToGrow"/> nights (HoeDirt.applySpeedIncreases: one day a phase in order,
    /// at most three passes, the first phase keeping one; phases at or below 0 are skipped).
    /// </summary>
    public int[] PhasesFor(int daysToGrow)
    {
        if (phaseDays == null) return System.Array.Empty<int>();
        int total = 0;
        foreach (int days in phaseDays) total += days;
        for (int remove = 0; remove <= total; remove++)
        {
            int[] left = (int[])phaseDays.Clone();
            int toRemove = remove;
            for (int pass = 0; toRemove > 0 && pass < 3; pass++)
                for (int i = 0; i < left.Length && toRemove > 0; i++)
                    if (i > 0 || left[i] > 1) { left[i]--; toRemove--; }
            int effective = 0;
            foreach (int days in left) effective += Mathf.Max(0, days);
            if (effective <= daysToGrow) return left;
        }
        return phaseDays;
    }

    /// <summary>Crop.coloredSourceRect: the flower head in the column after the final phase, tinted.</summary>
    public Sprite GetColoredSprite(bool regrowing, bool harvestedBefore)
    {
        if (cropAtlas == null || tintColors == null || tintColors.Length == 0) return null;
        // currentPhase + 1 + 1, the final phase being phaseDays.Length (99999 left out here).
        int column = harvestedBefore ? (regrowing ? 7 : 6) : FinalPhase + 2;
        int x = column * 16 + (spriteRow % 2) * 128;
        int y = cropAtlas.height - (spriteRow / 2 + 1) * 32;
        if (x + 16 > cropAtlas.width || y < 0) return null;
        return AtlasSprites.Get(cropAtlas, new Rect(x, y, 16, 32), new Vector2(0.5f, 0.25f), 16f);
    }

    public Sprite GetPhaseSprite(int phase, bool regrowing, bool harvestedBefore,
                                 int tileX = 0, int tileY = 0)
    {
        if (cropAtlas == null) return harvestItem != null ? harvestItem.icon : null;
        // Crop.getSourceRect alternates the two seed sprites by tile position.
        int column = harvestedBefore ? (regrowing ? 7 : 6) : phase == 0
            ? ((tileX * 7 + tileY * 11) & 1) : Mathf.Clamp(phase + 1, 1, 6);
        if (phaseSprites.TryGetValue(column, out var cached)) return cached;
        int x = column * 16 + (spriteRow % 2) * 128;
        int y = cropAtlas.height - (spriteRow / 2 + 1) * 32;
        if (x + 16 > cropAtlas.width || y < 0) return null;
        var sprite = Sprite.Create(cropAtlas, new Rect(x, y, 16, 32),
            new Vector2(0.5f, 0.25f), 16f);
        phaseSprites[column] = sprite;
        return sprite;
    }

    public void EnsureHarvestIcon()
    {
        if (harvestItem == null || harvestItem.icon != null || objectAtlas == null || harvestObjectIndex < 0) return;
        int columns = objectAtlas.width / 16;
        int x = harvestObjectIndex % columns * 16;
        int y = objectAtlas.height - (harvestObjectIndex / columns + 1) * 16;
        if (y >= 0) harvestItem.icon = Sprite.Create(objectAtlas, new Rect(x, y, 16, 16),
            new Vector2(0.5f, 0.5f), 16f);
    }
}
