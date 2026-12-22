using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// IClickableMenu.drawToolTip and drawHoverText with an item: the title box and its category line, the
/// description, the item's own rows (Boots, Ring and MeleeWeapon.drawTooltip), food and buffs, attachments,
/// and the money or the traded item at the bottom.
/// </summary>
internal static class ItemTooltip
{
    /// <summary>drawHoverText's currencySymbol.</summary>
    internal enum Currency { Gold = 0, StarToken = 1, QiCoin = 2, QiGem = 4 }

    private const int Buffer = 92, StatRow = 48, FoodRow = 34, NotFood = -300;
    private static readonly Color DarkRed = new(139f / 255f, 0f, 0f), DarkSlateGray = new(47f / 255f, 79f / 255f, 79f / 255f);
    private static Texture2D debris;

    // Data/ObjectInformation edibility below or at zero: those the server's catalog leaves out.
    private static readonly Dictionary<int, int> Unhealthy = new()
    {
        [18] = 0, [92] = -1, [128] = -40, [154] = -10, [165] = -50, [283] = -15, [305] = -15, [308] = -30, [402] = 0,
        [418] = 0, [420] = -20, [803] = -2
    };

    private readonly struct Row
    {
        internal readonly Rect Icon;
        internal readonly string Text;
        internal readonly Color Color;
        internal readonly bool Left;
        internal Row(int icon, string text, Color? color = null, bool left = false)
        {
            Icon = new Rect(icon, 428, 10, 10);
            Text = text;
            Color = color ?? Faded;
            Left = left;
        }
    }

    private static Color Faded => Alpha(GameText.TextColor, 0.9f);
    private static Color Alpha(Color color, float alpha) => new(color.r, color.g, color.b, alpha);

    private static int Width(string text, GameText.Face face = GameText.Face.Small) => (int)GameText.Measure(text, face);
    private static int Line => (int)GameText.LineHeight(GameText.Face.Small);
    private static int TitleLine => (int)GameText.LineHeight(GameText.Face.Dialogue);

    /// <summary>A text (and a title) without an item. A title alone is a plain hover text, as the original has no other.</summary>
    internal static void Draw(string title, string text, float canvasWidth, float canvasHeight, int money = -1,
        Currency currency = Currency.Gold)
    {
        if (string.IsNullOrEmpty(text)) (title, text) = (null, title);
        DrawBox(null, title, text, canvasWidth, canvasHeight, 0f, money, currency, null, 0);
    }

    /// <summary>drawToolTip(getDescription, DisplayName, item).</summary>
    /// <param name="held">An item hangs on the mouse: the box stands 40 px further off.</param>
    /// <param name="more">A line of our own under the description.</param>
    /// <param name="instead">Item.getHoverBoxText: what the box says in place of the description.</param>
    internal static void Draw(ItemData item, float canvasWidth, float canvasHeight, bool held = false, int money = -1,
        Currency currency = Currency.Gold, string title = null, string more = null, ItemData trade = null, int tradeAmount = 0,
        string instead = null)
    {
        if (item == null) return;
        title = string.IsNullOrEmpty(title) ? item.displayName : title;
        // Item.getDescriptionWidth: 272, or as wide as the name.
        float width = Mathf.Max(272f, Width(title, GameText.Face.Dialogue));
        string text = instead ?? string.Join("\n", GameText.Wrap(ItemDescriptions.Of(item), width, GameText.Face.Small));
        if (!string.IsNullOrEmpty(more))
            text += (text.Length > 0 ? "\n" : "") + string.Join("\n", GameText.Wrap(more, width, GameText.Face.Small));
        DrawBox(item, title, text.Length == 0 ? " " : text, canvasWidth, canvasHeight, held ? 40f : 0f, money, currency, trade, tradeAmount);
    }

    private static void DrawBox(ItemData item, string title, string text, float canvasWidth, float canvasHeight, float offset,
        int money, Currency currency, ItemData trade, int tradeAmount)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
        if (title == "") title = null;
        bool blank = text == " ";
        int lines = text.Split('\n').Length;
        var stats = Stats(item, out string[] widest);
        bool special = stats != null;
        var buffs = Buffs(item);
        int edibility = Edibility(item);
        var category = Category(item);
        int slots = AttachmentSlots(item);
        string moneyText = money > -1 ? money.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;

        int width = Mathf.Max(Width(text), title != null ? Width(title, GameText.Face.Dialogue) : 0) + 32;
        int height = Mathf.Max(60, lines * Line + 32 + (moneyText != null ? Line + 4 : 8) + (title != null ? TitleLine + 16 : 0));
        string need = trade != null ? tradeAmount + " " + trade.displayName : null;
        if (need != null) width = Mathf.Max(width, 128 + Width(need));
        if (buffs != null) height += buffs.Count * FoodRow + 4;
        height += 68 * slots;
        if (category != null)
        {
            width = Mathf.Max(width, Width(category.Value.Name) + 32);
            height += Line;
        }
        if (special)
        {
            foreach (string sample in widest) width = Mathf.Max(width, Width(sample) + Buffer);
            // MeleeWeapon counts its height anew, always with a category line and without the 8 px.
            if (item is MeleeWeaponData)
                height = Mathf.Max(60, (title != null ? TitleLine + 16 : 0) + 32) + Line + (moneyText != null ? Line + 4 : 0) + lines * Line;
            height += stats.Count * StatRow;
        }
        if (edibility != NotFood)
        {
            height += 40 * (edibility > 0 ? 2 : 1);
            width = Mathf.Max(width, Mathf.Max(Width("9999 Năng lượng"), Width("9999 Máu")) + Buffer);
        }
        if (buffs != null)
            foreach (var (index, _) in buffs) width = Mathf.Max(width, Width("9999 " + BuffNames[index]) + Buffer);

        Rect box = GameText.HoverPlace(Event.current.mousePosition + new Vector2(offset, offset), width, height, canvasWidth, canvasHeight);
        float x = box.x, y = box.y;
        StardewUiAtlas.DrawTextureBox(box, StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f);
        if (title != null)
        {
            int titleBox = TitleLine + 32 + (category != null ? Line : 0) - 4;
            StardewUiAtlas.DrawTextureBox(new Rect(x, y, width, titleBox), StardewUiAtlas.MenuTiles,
                StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f, drawShadow: false);
            StardewUiAtlas.DrawMenuTilesSprite(new Rect(x + 12f, y + titleBox, width - 24f, 4f), new Rect(44, 300, 4, 4));
            Text(x + 16f, y + 20f, title, GameText.TextColor, GameText.Shadow.Right, GameText.Face.Dialogue);
            y += TitleLine;
        }
        if (category != null)
        {
            Text(x + 16f, y + 16f, category.Value.Name, category.Value.Color, GameText.Shadow.Right);
            y += Line + (title != null ? 16f : 0f);
        }
        else if (title != null) y += 16f;

        if (special)
        {
            if (!blank) Text(x + 16f, y + 20f, text, GameText.TextColor, GameText.Shadow.Left);
            y += lines * Line;
            foreach (Row row in stats)
            {
                float left = row.Left ? 16f : 20f;
                Icon(new Rect(x + left, y + 20f, 40f, 40f), row.Icon);
                Text(x + left + (row.Left ? 44f : 48f), y + 28f, row.Text, row.Color, GameText.Shadow.Left);
                y += StatRow;
            }
        }
        else if (!blank)
        {
            Text(x + 16f, y + 20f, text, Faded, GameText.Shadow.Hover);
            y += lines * Line + 4f;
        }
        foreach (var row in FoodRows(item)) y = DrawFoodRow(x, y, row);
        if (slots > 0)
        {
            DrawAttachments(item, new Vector2(x + 16f, y + 16f));
            if (moneyText != null) y += 68f * slots;
        }
        if (moneyText != null)
        {
            Text(x + 16f, y + 20f, moneyText, GameText.TextColor, GameText.Shadow.Hover);
            DrawCoin(new Vector2(x + 16f + Width(moneyText), y + 16f), currency);
            y += 48f;
        }
        if (need == null) return;
        if (moneyText == null) y += 8f;
        StardewUiAtlas.DrawTextureBox(new Rect(x, y + 4f, width, Mathf.Max(Line + 21, 96)), StardewUiAtlas.MenuTiles,
            StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f);
        y += 20f;
        Text(x + 16f, y + 4f, need, GameText.TextColor, GameText.Shadow.Hover);
        ItemMenuDrawing.Draw(new Vector2(x + 37f + Width(need), y), trade, 1, 1f, details: false, shadow: false);
    }

    private static void Text(float x, float y, string text, Color color, GameText.Shadow shadow, GameText.Face face = GameText.Face.Small) =>
        GameText.DrawAt(new Vector2(x, y), text, face, color, shadow);

    /// <summary>Utility.drawWithShadow: the picture's own silhouette 4 px left and down, at 35%.</summary>
    internal static void Icon(Rect at, Rect source)
    {
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x - 4f, at.y + 4f, at.width, at.height), source, new Color(0f, 0f, 0f, 0.35f));
        StardewUiAtlas.DrawCursorsSprite(at, source);
    }

    /// <summary>The energy, health and buff rows of an item that can be eaten.</summary>
    internal static List<(Rect Icon, string Text)> FoodRows(ItemData item)
    {
        var rows = new List<(Rect, string)>();
        int edibility = Edibility(item);
        if (edibility == NotFood) return rows;
        int energy = Mathf.CeilToInt(edibility * 2.5f) + ItemQuality.Of(item.itemId) * edibility;
        rows.Add((new Rect(energy < 0 ? 140 : 0, 428, 10, 10), (energy > 0 ? "+" : "") + energy + " Năng lượng"));
        int health = energy > 0 ? NetworkCharacterStats.FoodHealth(item) : 0;
        if (health > 0) rows.Add((new Rect(0, 438, 10, 10), "+" + health + " Máu"));
        if (Buffs(item) is { } buffs)
            foreach (var (index, value) in buffs)
                rows.Add((new Rect(10 + index * 10, 428, 10, 10), (value > 0 ? "+" : "") + value + " " + BuffNames[index]));
        return rows;
    }

    /// <summary>One of those rows under the hover box's y2; gives the next one's.</summary>
    internal static float DrawFoodRow(float x, float y, (Rect Icon, string Text) row)
    {
        Icon(new Rect(x + 20f, y + 16f, 30f, 30f), row.Icon);
        Text(x + 54f, y + 16f, row.Text, GameText.TextColor, GameText.Shadow.Left);
        return y + FoodRow;
    }

    /// <param name="at">The end of the amount, 16 px under drawHoverText's y2.</param>
    private static void DrawCoin(Vector2 at, Currency currency)
    {
        switch (currency)
        {
            case Currency.StarToken:
                StardewUiAtlas.DrawCursorsSprite(new Rect(at.x + 12f, at.y - 5f, 32f, 32f), new Rect(338, 400, 8, 8));
                return;
            case Currency.QiCoin:
                StardewUiAtlas.DrawCursorsSprite(new Rect(at.x + 12f, at.y - 7f, 36f, 40f), new Rect(211, 373, 9, 10));
                return;
            case Currency.QiGem:
                if (Resources.Load<Texture2D>("Maps/springobjects") is Texture2D objects)
                    GUI.DrawTextureWithTexCoords(new Rect(at.x + 12f, at.y - 7f, 64f, 64f), objects,
                        StardewUiAtlas.ToUv(new Rect(858 % 24 * 16, 858 / 24 * 16, 16, 16), objects.width, objects.height));
                return;
        }
        if (debris == null) debris = Resources.Load<NpcCatalog>("NpcCatalog")?.debrisAtlas;
        if (debris == null) return;
        // TileSheets/debris tile 8, turned about its middle.
        int columns = debris.width / 16;
        GUI.DrawTextureWithTexCoords(new Rect(at.x + 20f - 32f, at.y + 16f - 32f, 64f, 64f), debris,
            StardewUiAtlas.ToUv(new Rect(8 % columns * 16, 8 / columns * 16, 16, 16), debris.width, debris.height));
    }

    // ----- What an item adds -----

    /// <summary>getCategoryName and getCategoryColor of any item; null when it has none.</summary>
    internal static (string Name, Color Color)? Category(ItemData item)
    {
        if (item == null) return null;
        string id = item.itemId ?? "";
        if (item is MeleeWeaponData weapon && !weapon.IsScythe())
            return ((weapon.weaponType switch
            {
                MeleeWeaponType.Dagger => "Dao găm", MeleeWeaponType.Club => "Chùy", _ => "Kiếm"
            }) + " cấp " + WeaponLevel(weapon), DarkSlateGray);
        if (item is SlingshotData || ItemMenuDrawing.IsTool(item) || item.kind == PlayerItemKind.WateringCan ||
            id.StartsWith("tool_", StringComparison.Ordinal)) return ("Dụng cụ", DarkSlateGray);
        if (IsRing(item)) return ("Nhẫn", Color.black);
        if (id.StartsWith("boot_", StringComparison.Ordinal)) return ("Giày", Color.black);
        return ItemCatalogInfo.Category(item);
    }

    private static bool IsRing(ItemData item) => EquipmentSlots.RingIndex(item.itemId) != 0 ||
        item.itemId?.StartsWith("ring_", StringComparison.Ordinal) == true;

    /// <summary>MeleeWeapon.getItemLevel.</summary>
    private static int WeaponLevel(MeleeWeaponData weapon)
    {
        bool dagger = weapon.weaponType == MeleeWeaponType.Dagger;
        float level = (int)((weapon.maxDamage + weapon.minDamage) / 2 * (1.0 + 0.03 * (Mathf.Max(0, (int)weapon.speed) + (dagger ? 15 : 0))));
        level += (int)(weapon.addedPrecision / 2 + weapon.addedDefense + (weapon.critChance - 0.02) * 200.0 + (weapon.critMultiplier - 3.0) * 6.0);
        if (weapon.itemId == "weapon_2") level += 20f;
        return (int)((level + weapon.addedDefense * 2) / 7.0 + 1.0);
    }

    /// <summary>The 48 px rows of Boots, Ring and MeleeWeapon.drawTooltip; null for items without a drawTooltip of their own.</summary>
    private static List<Row> Stats(ItemData item, out string[] widest)
    {
        widest = Array.Empty<string>();
        if (item == null) return null;
        var rows = new List<Row>();
        if (item is MeleeWeaponData weapon)
        {
            widest = new[] { "9999-9999 Sát thương", "9999 Tốc độ", "+9999 Phòng thủ", "+9999 Tỉ lệ chí mạng", "+9999 Sức chí mạng", "9999 Trọng lượng" };
            if (weapon.IsScythe()) return rows;
            bool club = weapon.weaponType == MeleeWeaponType.Club, dagger = weapon.weaponType == MeleeWeaponType.Dagger;
            rows.Add(new Row(120, $"{weapon.minDamage}-{Mathf.Max(weapon.minDamage, weapon.maxDamage)} Sát thương"));
            int speed = (int)weapon.speed + (club ? 8 : 0);
            if (speed != 0) rows.Add(new Row(130, (speed > 0 ? "+" : "") + speed / 2 + " Tốc độ", speed < 0 ? DarkRed : null));
            if (weapon.addedDefense > 0) rows.Add(new Row(110, "+" + weapon.addedDefense + " Phòng thủ"));
            float crit = dagger ? (weapon.critChance + 0.005f) * 1.12f : weapon.critChance;
            if (crit / 0.02 >= 1.10000002384186)
                rows.Add(new Row(40, "+" + (int)Math.Round((crit - 0.001) / 0.02) + " Tỉ lệ chí mạng"));
            double power = (weapon.critMultiplier - 3.0) / 0.02;
            if (power >= 1.0) rows.Add(new Row(160, "+" + (int)power + " Sức chí mạng", left: true));
            float usual = club ? 1.5f : dagger ? 0.5f : 1f;
            if (weapon.knockback != usual)
            {
                double weight = Math.Ceiling(Math.Abs(weapon.knockback - usual) * 10.0);
                rows.Add(new Row(70, (weight > usual ? "+" : "") + (int)weight + " Trọng lượng"));
            }
            return rows;
        }
        if (item.itemId?.StartsWith("boot_", StringComparison.Ordinal) == true)
        {
            widest = new[] { "+9999 Phòng thủ", "+9999 Miễn dịch" };
            var (defense, immunity) = EquipmentEffects.BootsStats(item.itemId);
            if (defense > 0) rows.Add(new Row(110, "+" + defense + " Phòng thủ"));
            if (immunity > 0) rows.Add(new Row(150, "+" + immunity + " Miễn dịch"));
            return rows;
        }
        if (!IsRing(item)) return null;
        widest = new[] { "+9999 Phòng thủ" };
        switch (item.itemId.Substring(item.itemId.IndexOf('_') + 1))
        {
            case "810": rows.Add(new Row(110, "+5 Phòng thủ")); break;
            case "887": rows.Add(new Row(150, "+4 Miễn dịch")); break;
            case "859": rows.Add(new Row(50, "+1 May mắn")); break;
        }
        return rows;
    }

    private static int Edibility(ItemData item)
    {
        if (item == null) return NotFood;
        if (item.IsEdible) return item.Edibility;
        return Unhealthy.TryGetValue(ItemCatalogInfo.ObjectOf(item.itemId).Index, out int known) ? known : NotFood;
    }

    // Strings/UI ItemHover_Buff0 to 11.
    private static readonly string[] BuffNames =
    {
        "Trồng trọt", "Câu cá", "Khai khoáng", "Đào bới", "May mắn", "Hái lượm", "Chế tạo", "Năng lượng tối đa",
        "Từ tính", "Tốc độ", "Phòng thủ", "Tấn công"
    };

    private static List<(int Index, int Value)> Buffs(ItemData item)
    {
        if (item == null || !item.IsEdible || item.Buff.Modifiers is not { HasAny: true } buff) return null;
        var values = new[] { buff.farming, buff.fishing, buff.mining, 0, buff.luck, buff.foraging, buff.crafting,
            buff.maxStamina, buff.magneticRadius, buff.speed, buff.defense, buff.attack };
        var rows = new List<(int, int)>();
        for (int i = 0; i < values.Length; i++) if (values[i] != 0) rows.Add((i, values[i]));
        return rows;
    }

    // ----- Attachments -----

    /// <summary>FishingRod.attachmentSlots by the rod's level, one for a slingshot.</summary>
    private static int AttachmentSlots(ItemData item) => item is SlingshotData ? 1
        : item?.kind == PlayerItemKind.FishingRod && ItemDescriptions.Rod is { } rod ? Mathf.Clamp(rod.upgradeLevel - 1, 0, 2) : 0;

    private static void DrawAttachments(ItemData item, Vector2 at)
    {
        if (item is SlingshotData)
        {
            DrawAttachment(at, 43, SlingshotPouch.Loaded?.itemId, SlingshotPouch.Loaded?.amount ?? 0);
            return;
        }
        OnlineFishingRod rod = ItemDescriptions.Rod;
        at.y += 4f;
        DrawAttachment(at, 36, rod.bait, rod.baitAmount);
        if (rod.HoldsTackle) DrawAttachment(at + new Vector2(0f, 68f), 37, rod.tackle, 1);
    }

    private static void DrawAttachment(Vector2 at, int emptyTile, string itemId, int amount)
    {
        StardewUiAtlas.DrawMenuTile(string.IsNullOrEmpty(itemId) ? emptyTile : 10, new Rect(at.x, at.y, 64f, 64f));
        if (!string.IsNullOrEmpty(itemId) &&
            LocationManager.LocalFarmerComponent<OnlineGameState>()?.ResolveItem(itemId) is ItemData attached)
            ItemMenuDrawing.Draw(at, attached, amount, 1f);
    }
}
