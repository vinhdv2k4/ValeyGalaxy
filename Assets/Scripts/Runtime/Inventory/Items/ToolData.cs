using UnityEngine;

/// <summary>
/// OOP & SOLID: Represents tools (Hoe, Axe, Pickaxe, WateringCan, etc.).
/// Inherits from ItemData ('Tool : Item').
/// Encapsulates upgrade levels, energy costs, and tool charging.
/// </summary>
[CreateAssetMenu(fileName = "NewTool", menuName = "Stardew/Inventory/Tool Data")]
public class ToolData : ItemData
{
    [Header("Tool Properties (Tool : Item)")]
    [Range(0, 4)]
    public int upgradeLevel = 0; // 0=Basic, 1=Copper, 2=Steel, 3=Gold, 4=Iridium
    public int initialParentTileIndex;
    public int currentParentTileIndex;
    public float staminaCost = 2f;
    public float animationSpeedModifier = 1f;

    protected virtual void Reset()
    {
        maxStackSize = 1;
        hasUseAnimation = true;
        useAnimation = FarmerAnimationAction.Tool;
    }

    public virtual bool IsHeavyHitter()
    {
        return kind == PlayerItemKind.Axe || kind == PlayerItemKind.Pickaxe || kind == PlayerItemKind.Hoe;
    }

    // TileSheets/tools: 21 sixteen-pixel columns; a tool frame is two tiles tall.
    private const int SheetColumns = 21, Tile = 16;

    /// <summary>Tool.UpgradeLevel: each level's frames sit 7 tiles on, and 21 more from Gold.</summary>
    internal static int TierShift(int level) => level * 7 + (level > 2 ? 21 : 0);

    /// <summary>
    /// Re-cuts the held and swing frames for this tool's upgrade level from the basic tool's
    /// (Axe_Index_189 and the rest, the held frame being the first, <paramref name="basicFirstTile"/>),
    /// so a Copper Axe swings a copper axe.
    /// </summary>
    internal void UseTierFrames(Texture2D toolsSheet, int basicFirstTile)
    {
        if (toolsSheet == null || upgradeLevel <= 0) return;
        int shift = TierShift(upgradeLevel);
        heldSprite = TierFrame(heldSprite, basicFirstTile, shift, toolsSheet);
        heldSpriteDown = TierFrame(heldSpriteDown, basicFirstTile, shift, toolsSheet);
        heldSpriteRight = TierFrame(heldSpriteRight, basicFirstTile, shift, toolsSheet);
        heldSpriteUp = TierFrame(heldSpriteUp, basicFirstTile, shift, toolsSheet);
        if (heldAnimationSprites == null) return;
        var frames = new Sprite[heldAnimationSprites.Length];
        for (int i = 0; i < frames.Length; i++)
            frames[i] = TierFrame(heldAnimationSprites[i], basicFirstTile + i, shift, toolsSheet);
        heldAnimationSprites = frames;
    }

    /// <summary>The same frame of the tools sheet, <paramref name="shift"/> tiles on, with the basic frame's size and pivot.</summary>
    private static Sprite TierFrame(Sprite basic, int fallbackIndex, int shift, Texture2D sheet)
    {
        if (basic == null) return null;
        int index = fallbackIndex;
        int marker = basic.name.LastIndexOf("_Index_", System.StringComparison.Ordinal);
        if (marker >= 0 && int.TryParse(basic.name.Substring(marker + 7), out int named)) index = named;
        index += shift;
        Rect rect = basic.rect;
        var pivot = new Vector2(basic.pivot.x / rect.width, basic.pivot.y / rect.height);
        return AtlasSprites.FromTop(sheet, index % SheetColumns * Tile, index / SheetColumns * Tile,
            (int)rect.width, (int)rect.height, pivot, basic.pixelsPerUnit) ?? basic;
    }
}
