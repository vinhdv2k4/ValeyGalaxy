using System;
using UnityEngine;

/// <summary>
/// Item.drawInMenu in IMGUI: one item in a 64 px slot, by kind (Object, big craftable, Ring, Boots, Tool,
/// MeleeWeapon, WateringCan, Slingshot, Hat, Furniture), with its shadow, count, quality star, water gauge
/// and cooldown block.
/// </summary>
internal static class ItemMenuDrawing
{
    private static readonly Color DodgerBlue = new(30f / 255f, 144f / 255f, 1f);
    private static Texture2D shadowTexture;
    private static PlayerFarmingInteractor waterSource;

    /// <param name="at">The slot's top left corner (the original's location).</param>
    /// <param name="scale">scaleSize: 1 fills the slot.</param>
    /// <param name="details">False is StackDrawType.Hide: no count, star, gauge or cooldown.</param>
    /// <param name="shadow">drawShadow.</param>
    internal static void Draw(Vector2 at, ItemData item, int amount, float scale, float alpha = 1f,
        bool details = true, bool shadow = true)
    {
        if (item == null || Event.current.type != EventType.Repaint) return;
        string id = ItemQuality.BaseId(item.itemId) ?? "";
        if (item is MeleeWeaponData weapon) DrawWeapon(at, weapon, scale, alpha, details, shadow);
        else if (item is SlingshotData) DrawSlingshot(at, item, scale, alpha, details);
        else if (item.kind == PlayerItemKind.WateringCan) DrawWateringCan(at, item, scale, alpha, details);
        else if (IsTool(item)) DrawCentred(at + new Vector2(32f, 32f), item.GetIcon(), 4f * scale, alpha);
        else if (id.StartsWith("big_craftable_", StringComparison.Ordinal))
        {
            DrawCentred(at + new Vector2(32f, 32f), item.GetIcon(), 4f * (scale < 0.2f ? scale : scale / 2f), alpha);
            if (details) DrawCount(at, item, amount, scale, 2f);
        }
        else if (IsHat(item)) DrawCentred(at + new Vector2(32f, 32f), item.GetIcon(), 4f * scale * 0.75f, alpha);
        else if (id.StartsWith("furniture", StringComparison.Ordinal) && item.GetIcon() is Sprite piece)
        {
            DrawCentred(at + new Vector2(32f, 32f), piece, FurnitureScale(piece.rect) * scale, alpha);
            if (details) DrawCount(at, item, amount, scale, 2f);
        }
        else DrawObject(at, item, id, amount, scale, alpha, details, shadow);
    }

    /// <summary>Object.drawInMenu of a recipe: what it makes, faint, under the recipe's scroll (object 451).</summary>
    internal static void DrawRecipe(Vector2 at, ItemData item, float scale)
    {
        if (item == null || Event.current.type != EventType.Repaint) return;
        Draw(at, item, 1, scale * 0.75f, 0.5f, details: false);
        if (recipeSheet == null) recipeSheet = Resources.Load<Texture2D>("Maps/springobjects");
        if (recipeSheet == null) return;
        int perRow = recipeSheet.width / 16;
        StardewUiAtlas.DrawSheet(recipeSheet, new Rect(at.x + 16f, at.y + 16f, 48f, 48f), new Rect(451 % perRow * 16, 451 / perRow * 16, 16, 16), Color.white);
    }

    private static Texture2D recipeSheet;

    internal static bool IsTool(ItemData item) => item is ToolData || item.kind is PlayerItemKind.Hoe or
        PlayerItemKind.Axe or PlayerItemKind.Pickaxe or PlayerItemKind.Sword or PlayerItemKind.FishingRod or
        PlayerItemKind.Shears or PlayerItemKind.MilkPail or PlayerItemKind.Pan;

    // characters/Farmer/hats has 20x20 cells; everything else in a bag is 16 px wide.
    internal static bool IsHat(ItemData item) => item.GetIcon() is Sprite icon && icon.rect.width == 20f && icon.rect.height == 20f;

    /// <summary>Furniture.getScaleSize, by the picture's size in tiles.</summary>
    private static float FurnitureScale(Rect source)
    {
        int wide = (int)source.width / 16, high = (int)source.height / 16;
        if (wide >= 7) return 0.5f;
        if (wide >= 6) return 0.66f;
        if (wide >= 5) return 0.75f;
        if (high >= 5) return 0.8f;
        if (high >= 3) return 1f;
        return wide <= 2 ? 2f : 1f;
    }

    private static void DrawObject(Vector2 at, ItemData item, string id, int amount, float scale, float alpha,
        bool details, bool shadow)
    {
        // Rings and boots have no shadow of their own; neither has the Artifact Spot (590).
        bool wearable = EquipmentSlots.RingIndex(item.itemId) != 0 || id.StartsWith("ring_", StringComparison.Ordinal) ||
            id.StartsWith("boot_", StringComparison.Ordinal);
        if (shadow && !wearable && id != "object_590") DrawShadow(at + new Vector2(32f, 48f));
        // The origin is scaled as well (new Vector2(8, 8) * scaleSize), so a smaller item sits a little up and left of the middle.
        float corner = wearable ? 32f * scale : (int)(32f * scale);
        corner -= 32f * scale * scale;
        DrawSprite(new Rect(at.x + corner, at.y + corner, 64f * scale, 64f * scale), item.GetIcon(), alpha);
        if (!details) return;
        if (!wearable) DrawCount(at, item, amount, scale, 1f);
        if (ItemQuality.StarSource(item.itemId) is not Rect star) return;
        // Iridium stars breathe: (cos(ms * pi / 512) + 1) * 0.05 of the second's milliseconds.
        float swell = ItemQuality.Of(item.itemId) < 4 ? 0f
            : (Mathf.Cos((int)(Time.unscaledTime * 1000f % 1000f) * Mathf.PI / 512f) + 1f) * 0.05f;
        float size = 8f * 3f * scale * (1f + swell);
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x + 12f - size / 2f, at.y + 52f + swell - size / 2f, size, size),
            star, new Color(1f, 1f, 1f, alpha));
    }

    private static void DrawShadow(Vector2 centre)
    {
        if (shadowTexture == null) shadowTexture = Resources.Load<NpcCatalog>("NpcCatalog")?.shadowTexture;
        if (shadowTexture == null) return;
        // The origin is Bounds.Center, whole pixels: (6, 3) of the 12x7 picture. The shadow keeps its strength when the slot fades.
        Color previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, 0.5f);
        GUI.DrawTexture(new Rect(centre.x - shadowTexture.width / 2 * 3f, centre.y - shadowTexture.height / 2 * 3f,
            shadowTexture.width * 3f, shadowTexture.height * 3f), shadowTexture);
        GUI.color = previous;
    }

    private static void DrawWeapon(Vector2 at, MeleeWeaponData weapon, float scale, float alpha, bool details, bool shadow)
    {
        // A scythe has no special move; without the slot's details the icon neither swells nor cools down.
        bool special = shadow && details && !weapon.IsScythe();
        float added = special ? WeaponCooldowns.AddedScale(weapon.weaponType) : 0f;
        Vector2 centre = at + (weapon.weaponType == MeleeWeaponType.Dagger ? new Vector2(38f, 25f) : new Vector2(32f, 32f));
        DrawCentred(centre, weapon.GetIcon(), 4f * (scale + added), alpha);
        float left = special ? WeaponCooldowns.Remaining(weapon.weaponType) : 0f;
        if (left <= 0f) return;
        int height = (int)(left * 64f);
        Fill(new Rect((int)at.x, (int)at.y + 64 - height, 64f, height), new Color(1f, 0f, 0f, 0.66f));
    }

    private static void DrawSlingshot(Vector2 at, ItemData item, float scale, float alpha, bool details)
    {
        DrawCentred(at + new Vector2(32f, 29f), item.GetIcon(), 4f * scale, alpha);
        // The loaded ammo's count, even a single one.
        if (details && SlingshotPouch.Loaded is { amount: > 0 } ammo) DrawDigits(at, ammo.amount, scale, 2f);
    }

    private static void DrawWateringCan(Vector2 at, ItemData item, float scale, float alpha, bool details)
    {
        DrawCentred(at + new Vector2(32f, 32f - 12f), item.GetIcon(), 4f * scale, alpha);
        if (!details) return;
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x + 4f, at.y + 44f, 56f, 20f), new Rect(297, 420, 14, 5),
            new Color(1f, 1f, 1f, alpha));
        if (waterSource == null) waterSource = LocationManager.LocalFarmerComponent<PlayerFarmingInteractor>();
        if (waterSource == null || waterSource.WaterCapacity <= 0) return;
        int width = (int)(Mathf.Clamp01((float)waterSource.WaterLeft / waterSource.WaterCapacity) * 48f);
        Fill(new Rect((int)at.x + 8, (int)at.y + 48, width, 8f),
            new Color(DodgerBlue.r, DodgerBlue.g, DodgerBlue.b, 0.7f * alpha));
    }

    private static void DrawCount(Vector2 at, ItemData item, int amount, float scale, float below)
    {
        if (item.maxStackSize > 1 && amount > 1 && amount != int.MaxValue && scale > 0.3f) DrawDigits(at, amount, scale, below);
    }

    /// <summary>The count in the bottom right corner: 18 scaled pixels up from the slot's end.</summary>
    private static void DrawDigits(Vector2 at, int amount, float scale, float below)
    {
        int digits = amount.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        // Utility.getWidthOfTinyDigitString, plus one scaled pixel.
        float x = 64 - (int)(digits * 5 * 3f * scale) + 3f * scale;
        DrawTinyDigits(amount, at + new Vector2(x, 64f - 18f * scale + below), 3f * scale, Color.white);
    }

    /// <summary>Utility.drawTinyDigits: 5x7 digits, each one pixel closer than its width.</summary>
    internal static void DrawTinyDigits(int number, Vector2 at, float scale, Color color)
    {
        string digits = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        int advance = (int)(5f * scale) - 1;
        for (int i = 0; i < digits.Length; i++)
            StardewUiAtlas.DrawCursorsSprite(new Rect(at.x + i * advance, at.y, 5f * scale, 7f * scale),
                StardewUiAtlas.TinyDigitSource(digits[i]), color);
    }

    private static void DrawCentred(Vector2 centre, Sprite sprite, float scale, float alpha)
    {
        if (sprite == null) return;
        var size = new Vector2(sprite.rect.width * scale, sprite.rect.height * scale);
        DrawSprite(new Rect(centre - size / 2f, size), sprite, alpha);
    }

    private static void DrawSprite(Rect destination, Sprite sprite, float alpha)
    {
        if (sprite == null || sprite.texture == null) return;
        Texture2D texture = sprite.texture;
        Rect source = sprite.rect;
        Color previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTextureWithTexCoords(destination, texture, new Rect(source.x / texture.width, source.y / texture.height,
            source.width / texture.width, source.height / texture.height));
        GUI.color = previous;
    }

    private static void Fill(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
