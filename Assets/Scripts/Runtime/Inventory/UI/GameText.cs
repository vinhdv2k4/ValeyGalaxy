using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Regular fonts for IMGUI: dialogueFont for names, prices,
/// descriptions and dialogue, and smallFont for tooltip bodies.
/// stays for titles and scrolls. Vietnamese letters are drawn as the base glyph plus pixel
/// diacritics in the font's own pixel size, with the original drop shadow.
/// </summary>
internal static class GameText
{
    internal enum Face { Dialogue, Small }

    internal static readonly Color TextColor = new(86f / 255f, 22f / 255f, 12f / 255f);
    internal static readonly Color ShadowColor = new(221f / 255f, 148f / 255f, 84f / 255f);

    private enum Mark { None, Grave, Acute, Hook, Tilde, Dot, Circumflex, Breve, Horn, Stroke }

    private static readonly Dictionary<char, (char Base, Mark Shape, Mark Tone)> Vietnamese = BuildTable();
    private static Texture2D dialogueAtlas, smallAtlas;

    private static Dictionary<char, (char, Mark, Mark)> BuildTable()
    {
        var table = new Dictionary<char, (char, Mark, Mark)>();
        Mark[] tones = { Mark.None, Mark.Grave, Mark.Acute, Mark.Hook, Mark.Tilde, Mark.Dot };
        void Row(string letters, char baseChar, Mark shape)
        {
            for (int i = 0; i < letters.Length && i < tones.Length; i++)
                if (letters[i] != baseChar || shape != Mark.None) table[letters[i]] = (baseChar, shape, tones[i]);
        }
        Row("aàáảãạ", 'a', Mark.None); Row("ăằắẳẵặ", 'a', Mark.Breve); Row("âầấẩẫậ", 'a', Mark.Circumflex);
        Row("eèéẻẽẹ", 'e', Mark.None); Row("êềếểễệ", 'e', Mark.Circumflex); Row("iìíỉĩị", 'i', Mark.None);
        Row("oòóỏõọ", 'o', Mark.None); Row("ôồốổỗộ", 'o', Mark.Circumflex); Row("ơờớởỡợ", 'o', Mark.Horn);
        Row("uùúủũụ", 'u', Mark.None); Row("ưừứửữự", 'u', Mark.Horn); Row("yỳýỷỹỵ", 'y', Mark.None);
        Row("AÀÁẢÃẠ", 'A', Mark.None); Row("ĂẰẮẲẴẶ", 'A', Mark.Breve); Row("ÂẦẤẨẪẬ", 'A', Mark.Circumflex);
        Row("EÈÉẺẼẸ", 'E', Mark.None); Row("ÊỀẾỂỄỆ", 'E', Mark.Circumflex); Row("IÌÍỈĨỊ", 'I', Mark.None);
        Row("OÒÓỎÕỌ", 'O', Mark.None); Row("ÔỒỐỔỖỘ", 'O', Mark.Circumflex); Row("ƠỜỚỞỠỢ", 'O', Mark.Horn);
        Row("UÙÚỦŨỤ", 'U', Mark.None); Row("ƯỪỨỬỮỰ", 'U', Mark.Horn); Row("YỲÝỶỸỴ", 'Y', Mark.None);
        table['đ'] = ('d', Mark.Stroke, Mark.None);
        table['Đ'] = ('D', Mark.Stroke, Mark.None);
        return table;
    }

    private static Texture2D Atlas(Face face) => face == Face.Dialogue
        ? dialogueAtlas != null ? dialogueAtlas : dialogueAtlas = Resources.Load<Texture2D>("Fonts/SpriteFont1")
        : smallAtlas != null ? smallAtlas : smallAtlas = Resources.Load<Texture2D>("Fonts/SmallFont");

    private static ClockSpriteFont.Glyph Glyph(Face face, char c)
    {
        int index = c >= 32 && c <= 126 ? c - 32 : 0;
        return face == Face.Dialogue ? ClockSpriteFont.Ascii[index] : SmallSpriteFont.Ascii[index];
    }

    /// <summary>Size of one font pixel: SpriteFont1 is drawn at 3x, SmallFont at 2x.</summary>
    private static float Pixel(Face face) => face == Face.Dialogue ? 3f : 2f;

    internal static float LineHeight(Face face, float scale = 1f) => (face == Face.Dialogue ? 44f : 30f) * scale;

    /// <summary>True when every character is printable ASCII or a Vietnamese letter.</summary>
    internal static bool CanDraw(string text)
    {
        if (text == null) return true;
        foreach (char c in text)
            if (!(c >= 32 && c <= 126) && c != (char)10 && c != (char)13 && !Vietnamese.ContainsKey(c)) return false;
        return true;
    }

    private static char BaseOf(char c) => Vietnamese.TryGetValue(c, out var entry) ? entry.Base : c;

    internal static float Measure(string text, Face face, float scale = 1f)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        float widest = 0f, width = 0f;
        foreach (char c in text)
        {
            if (c == '\n') { widest = Mathf.Max(widest, width); width = 0f; continue; }
            width += Glyph(face, BaseOf(c)).Advance * scale;
        }
        return Mathf.Max(widest, width);
    }

    /// <summary>Breaks text into lines no wider than <paramref name="width"/>.</summary>
    internal static List<string> Wrap(string text, float width, Face face, float scale = 1f)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(text)) return lines;
        foreach (string paragraph in text.Replace("^", "\n").Split('\n'))
        {
            string line = "";
            foreach (string word in paragraph.Split(' '))
            {
                string candidate = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && Measure(candidate, face, scale) > width)
                {
                    lines.Add(line);
                    line = word;
                }
                else line = candidate;
            }
            lines.Add(line);
        }
        return lines;
    }

    internal static float MeasureHeight(string text, float width, Face face, float scale = 1f) =>
        Wrap(text, width, face, scale).Count * LineHeight(face, scale);

    /// <summary>
    /// Draws wrapped text with the original drop shadow: drawHoverText's three offsets to the right and down, or
    /// (<paramref name="leftShadow"/>) Utility.drawTextWithShadow's two, to the left and down.
    /// </summary>
    internal static void Draw(Rect bounds, string text, Face face, Color? color = null, float scale = 1f,
        bool centered = false, bool shadow = true, bool leftShadow = false)
    {
        if (string.IsNullOrEmpty(text) || Event.current.type != EventType.Repaint) return;
        Texture2D atlas = Atlas(face);
        if (atlas == null) return;
        Color tint = color ?? TextColor;
        Color previous = GUI.color;
        float y = bounds.y;
        foreach (string line in Wrap(text, bounds.width, face, scale))
        {
            float x = centered ? bounds.x + (bounds.width - Measure(line, face, scale)) * 0.5f : bounds.x;
            if (shadow && leftShadow)
            {
                GUI.color = new Color(ShadowColor.r, ShadowColor.g, ShadowColor.b, tint.a);
                float offset = face == Face.Dialogue ? 3f : 2f;
                DrawLine(atlas, face, line, x - offset, y + offset, scale);
                DrawLine(atlas, face, line, x, y + offset, scale);
            }
            else if (shadow)
            {
                GUI.color = new Color(ShadowColor.r, ShadowColor.g, ShadowColor.b, tint.a);
                DrawLine(atlas, face, line, x + 2f * scale, y + 2f * scale, scale);
                DrawLine(atlas, face, line, x, y + 2f * scale, scale);
                DrawLine(atlas, face, line, x + 2f * scale, y, scale);
            }
            GUI.color = tint;
            DrawLine(atlas, face, line, x, y, scale);
            y += LineHeight(face, scale);
            if (y > bounds.yMax + 1f) break;
        }
        GUI.color = previous;
    }

    private static void DrawLine(Texture2D atlas, Face face, string line, float x, float y, float scale)
    {
        float pixel = Pixel(face) * scale;
        foreach (char c in line)
        {
            Mark shape = Mark.None, tone = Mark.None;
            char letter = c;
            if (Vietnamese.TryGetValue(c, out var entry)) (letter, shape, tone) = entry;
            ClockSpriteFont.Glyph glyph = Glyph(face, letter);
            var rect = new Rect(x + glyph.Left * scale, y + glyph.Top * scale, glyph.Width * scale, glyph.Height * scale);
            GUI.DrawTextureWithTexCoords(rect, atlas, new Rect((float)glyph.X / atlas.width,
                1f - (float)(glyph.Y + glyph.Height) / atlas.height,
                (float)glyph.Width / atlas.width, (float)glyph.Height / atlas.height));
            if (shape != Mark.None || tone != Mark.None) DrawMarks(rect, shape, tone, pixel, char.IsUpper(letter));
            x += glyph.Advance * scale;
        }
    }

    // Diacritic shapes in font pixels: (column, row) cells, with their width and height.
    private static readonly Dictionary<Mark, (int W, int H, Vector2Int[] Cells)> Shapes = new()
    {
        [Mark.Grave] = (2, 2, new[] { new Vector2Int(0, 0), new Vector2Int(1, 1) }),
        [Mark.Acute] = (2, 2, new[] { new Vector2Int(1, 0), new Vector2Int(0, 1) }),
        [Mark.Hook] = (2, 3, new[] { new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(1, 1), new Vector2Int(0, 2) }),
        [Mark.Tilde] = (4, 2, new[] { new Vector2Int(1, 0), new Vector2Int(3, 0), new Vector2Int(0, 1), new Vector2Int(2, 1) }),
        [Mark.Circumflex] = (3, 2, new[] { new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(2, 1) }),
        [Mark.Breve] = (3, 2, new[] { new Vector2Int(0, 0), new Vector2Int(2, 0), new Vector2Int(1, 1) }),
        [Mark.Dot] = (1, 1, new[] { new Vector2Int(0, 0) }),
    };

    private static void DrawMarks(Rect glyph, Mark shape, Mark tone, float pixel, bool upper)
    {
        float centerX = glyph.center.x;
        float top = glyph.y - pixel;
        if (shape is Mark.Circumflex or Mark.Breve)
        {
            var s = Shapes[shape];
            top -= s.H * pixel;
            Cells(s, centerX - s.W * pixel * 0.5f, top, pixel);
        }
        else if (shape == Mark.Horn)
        {
            Fill(new Rect(glyph.xMax - pixel * 0.5f, glyph.y - pixel, pixel, pixel * 2f));
            Fill(new Rect(glyph.xMax - pixel * 0.5f - pixel, glyph.y - pixel * 2f, pixel, pixel));
        }
        else if (shape == Mark.Stroke)
        {
            float barY = glyph.y + glyph.height * (upper ? 0.45f : 0.2f);
            float barX = upper ? glyph.x - pixel : glyph.xMax - pixel * 3f;
            Fill(new Rect(barX, barY, pixel * 3f, pixel));
        }
        if (tone == Mark.None) return;
        var t = Shapes[tone];
        if (tone == Mark.Dot)
        {
            Cells(t, centerX - pixel * 0.5f, glyph.yMax + pixel, pixel);
            return;
        }
        float right = shape == Mark.Circumflex ? pixel * 1.5f : 0f;
        Cells(t, centerX - t.W * pixel * 0.5f + right, top - t.H * pixel - (shape == Mark.Circumflex ? 0f : 0f), pixel);
    }

    private static void Cells((int W, int H, Vector2Int[] Cells) shape, float x, float y, float pixel)
    {
        foreach (Vector2Int cell in shape.Cells) Fill(new Rect(x + cell.x * pixel, y + cell.y * pixel, pixel, pixel));
    }

    private static void Fill(Rect rect) => GUI.DrawTexture(rect, Texture2D.whiteTexture);

    /// <summary>
    /// The original hover box: menu-frame box, an optional title in the dialogue font, then the
    /// body in the small font. Placed beside the mouse and kept inside the canvas.
    /// </summary>
    // Cursors.png icons used by the hover box's buff rows (IClickableMenu.drawHoverText).
    internal static readonly Rect EnergyIcon = new(0, 428, 10, 10);
    internal static readonly Rect HealthIcon = new(0, 438, 10, 10);

    /// <summary>
    /// drawHoverText's place: 32 px right and below the mouse; past the right edge it slides back and 16 px
    /// down, past the bottom it slides up and 16 px right.
    /// </summary>
    private static Rect HoverPlace(Vector2 mouse, float width, float height, float canvasWidth, float canvasHeight)
    {
        float x = mouse.x + 32f, y = mouse.y + 32f;
        if (x + width > canvasWidth)
        {
            x = canvasWidth - width;
            y += 16f;
        }
        if (y + height > canvasHeight)
        {
            x += 16f;
            if (x + width > canvasWidth) x = canvasWidth - width;
            y = canvasHeight - height;
        }
        return new Rect(x, y, width, height);
    }

    /// <summary>IClickableMenu.drawHoverText with a text alone, at the mouse; its lines are not wrapped.</summary>
    internal static void DrawHoverText(string text, Face face, float canvasWidth, float canvasHeight)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
        Vector2 size = HoverSize(text, face);
        DrawHoverBox(HoverPlace(Event.current.mousePosition, size.x, size.y, canvasWidth, canvasHeight), text, face, 1f);
    }

    /// <summary>The hover box around a text: 16 px on each side, 20 above and below.</summary>
    internal static Vector2 HoverSize(string text, Face face)
    {
        float width = 0f;
        string[] lines = text.Split('\n');
        foreach (string line in lines) width = Mathf.Max(width, Measure(line, face));
        return new Vector2(width + 32f, lines.Length * LineHeight(face) + 40f);
    }

    internal static void DrawHoverBox(Rect box, string text, Face face, float alpha)
    {
        StardewUiAtlas.DrawTextureBox(box, StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect,
            new Color(1f, 1f, 1f, alpha), 1f);
        Draw(new Rect(box.x + 16f, box.y + 20f, box.width, box.height), text, face,
            new Color(TextColor.r, TextColor.g, TextColor.b, alpha));
    }

    internal static void DrawTooltip(string title, string body, float canvasWidth, float canvasHeight) =>
        DrawTooltip(title, body, canvasWidth, canvasHeight, null);

    /// <summary>The hover box with rows of an icon and a value under the body, such as "+50 Năng lượng".</summary>
    /// <param name="categoryOf">The item whose category line (Object.getCategoryName, in its colour) goes under the title.</param>
    /// <param name="price">moneyAmountToDisplayAtBottom: a price and a coin at the bottom, or -1.</param>
    internal static void DrawTooltip(string title, string body, float canvasWidth, float canvasHeight,
        IReadOnlyList<(Rect Icon, string Text)> rows, ItemData categoryOf = null, int price = -1)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(title) && string.IsNullOrEmpty(body)) return;
        var category = string.IsNullOrEmpty(title) ? null : ItemCatalogInfo.Category(categoryOf);
        float categoryHeight = category != null ? LineHeight(Face.Small) : 0f;
        string priceText = price > -1 ? price.ToString() : null;
        const float coinWidth = 27f;
        // IClickableMenu.drawHoverText: rows 34 px apart, the 10x10 icon at 3x at x + 20, its text at x + 54.
        const float rowHeight = 34f, iconSize = 30f, iconGap = 4f;
        int rowCount = rows?.Count ?? 0;
        const float padding = 20f, maxText = 360f;
        float titleWidth = Measure(title, Face.Dialogue);
        float bodyWidth = Mathf.Min(maxText, Measure(body, Face.Small));
        float rowsWidth = 0f;
        for (int i = 0; i < rowCount; i++)
            rowsWidth = Mathf.Max(rowsWidth, iconSize + iconGap + Measure(rows[i].Text, Face.Small));
        if (category != null) titleWidth = Mathf.Max(titleWidth, Measure(category.Value.Name, Face.Small));
        if (priceText != null) rowsWidth = Mathf.Max(rowsWidth, Measure(priceText, Face.Small) + 20f + coinWidth);
        float textWidth = Mathf.Clamp(Mathf.Max(Mathf.Max(titleWidth, bodyWidth), rowsWidth), 60f,
            Mathf.Max(maxText, Mathf.Max(titleWidth, rowsWidth)));
        float titleHeight = string.IsNullOrEmpty(title) ? 0f : LineHeight(Face.Dialogue);
        float bodyHeight = string.IsNullOrEmpty(body) ? 0f : MeasureHeight(body, textWidth, Face.Small);
        float w = textWidth + padding * 2f + 4f;
        bool titleBoxed = titleHeight > 0f && (bodyHeight > 0f || rowCount > 0 || category != null || priceText != null);
        float h = titleHeight + categoryHeight + bodyHeight + rowCount * rowHeight + padding * 2f +
                  (titleBoxed ? 18f : 0f) + (rowCount > 0 ? 6f : 0f) +
                  (priceText != null ? LineHeight(Face.Small) + 4f : 0f);
        Vector2 mouse = Event.current.mousePosition;
        Rect box = HoverPlace(mouse, w, h, canvasWidth, canvasHeight);
        StardewUiAtlas.DrawTextureBox(box, StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f);
        if (titleBoxed)
        {
            // drawHoverText: a second, shadowless box around the title (and category line), closed by
            // the menu divider (44, 300).
            float titleBox = titleHeight + categoryHeight + 32f - 4f;
            StardewUiAtlas.DrawTextureBox(new Rect(box.x, box.y, w, titleBox), StardewUiAtlas.MenuTiles,
                StardewUiAtlas.MenuBoxSourceRect, Color.white, 1f, false);
            StardewUiAtlas.DrawMenuTilesSprite(new Rect(box.x + 12f, box.y + titleBox, w - 24f, 4f), new Rect(44, 300, 4, 4));
        }
        float cursor = box.y + padding - 2f;
        if (titleHeight > 0f)
        {
            Draw(new Rect(box.x + padding, cursor, textWidth + 4f, titleHeight), title, Face.Dialogue);
            // The body is drawn at y1 + title + 16 + 20 (y2 = y1 + 16, text at y2 + 20).
            cursor += titleHeight;
            if (category != null)
            {
                // The category in its colour just under the title, inside the title box.
                Draw(new Rect(box.x + padding, cursor - 4f, textWidth + 4f, categoryHeight), category.Value.Name,
                    Face.Small, category.Value.Color);
                cursor += categoryHeight;
            }
            cursor += titleBoxed ? 18f : -4f;
        }
        if (bodyHeight > 0f) Draw(new Rect(box.x + padding, cursor, textWidth + 4f, bodyHeight), body, Face.Small);
        cursor += bodyHeight + 6f;
        for (int i = 0; i < rowCount; i++, cursor += rowHeight)
        {
            StardewUiAtlas.DrawCursorsSprite(new Rect(box.x + padding, cursor + (rowHeight - iconSize) * 0.5f, iconSize, iconSize),
                rows[i].Icon);
            Draw(new Rect(box.x + padding + iconSize + iconGap, cursor, textWidth - iconSize - iconGap + 4f, rowHeight),
                rows[i].Text, Face.Small);
        }
        if (priceText != null)
        {
            // The amount, then the gold coin 20 px after it.
            float amountWidth = Measure(priceText, Face.Small);
            Draw(new Rect(box.x + padding, cursor, amountWidth + 4f, LineHeight(Face.Small)), priceText, Face.Small);
            StardewUiAtlas.DrawCursorsSprite(new Rect(box.x + padding + amountWidth + 12f, cursor, coinWidth, 30f),
                new Rect(193, 373, 9, 10));
        }
    }

    /// <summary>What eating an item gives back, as hover-box rows; none for items that are not food.</summary>
    internal static List<(Rect Icon, string Text)> FoodRows(ItemData item)
    {
        if (item == null) return null;
        if (item.itemId == "object_434")
            return new List<(Rect, string)> { (EnergyIcon, "+" + NetworkCharacterStats.EnergyPerStardrop + " Năng lượng tối đa") };
        if (!item.IsEdible) return null;
        var rows = new List<(Rect, string)>
        {
            (EnergyIcon, "+" + NetworkCharacterStats.FoodEnergy(item) + " Năng lượng"),
            (HealthIcon, "+" + NetworkCharacterStats.FoodHealth(item) + " Máu")
        };
        // IClickableMenu.drawHoverText's buff rows: Cursors icon 10 + index * 10 at y 428.
        var buff = item.Buff.Modifiers;
        if (buff != null && buff.HasAny)
        {
            AddBuff(rows, 0, buff.farming, "Trồng trọt");
            AddBuff(rows, 1, buff.fishing, "Câu cá");
            AddBuff(rows, 2, buff.mining, "Khai khoáng");
            AddBuff(rows, 4, buff.luck, "May mắn");
            AddBuff(rows, 5, buff.foraging, "Hái lượm");
            AddBuff(rows, 6, buff.crafting, "Chế tạo");
            AddBuff(rows, 7, buff.maxStamina, "Năng lượng tối đa");
            AddBuff(rows, 8, buff.magneticRadius, "Phạm vi hút");
            AddBuff(rows, 9, buff.speed, "Tốc độ");
            AddBuff(rows, 10, buff.defense, "Phòng thủ");
            AddBuff(rows, 11, buff.attack, "Tấn công");
        }
        return rows;
    }

    // Cursors.png 10x10 stat icons at y 428 (x = 10 + buff index * 10, as the original lays them out).
    private static Rect StatIcon(int x) => new(x, 428, 10, 10);
    private static readonly Rect AttackIcon = StatIcon(120), DefenseIcon = StatIcon(110), ImmunityIcon = StatIcon(150),
        LuckIcon = StatIcon(50), SpeedIcon = StatIcon(130), CritChanceIcon = StatIcon(40), CritPowerIcon = StatIcon(160),
        KnockbackIcon = StatIcon(70), MagnetIcon = StatIcon(90), MoveSpeedIcon = StatIcon(100);

    private static void AddBuff(List<(Rect, string)> rows, int index, int value, string label)
    {
        if (value != 0) rows.Add((StatIcon(10 + index * 10), (value > 0 ? "+" : "") + value + " " + label));
    }

    /// <summary>
    /// The stat rows under an item's hover box: food (energy, health, buffs), boots (Boots.drawTooltip:
    /// defense, immunity), rings (Ring.drawTooltip and what each ring does here) and melee weapons
    /// (damage, speed, defense, crits, knockback). Null when the item has none.
    /// </summary>
    internal static List<(Rect Icon, string Text)> ItemRows(ItemData item)
    {
        if (item == null) return null;
        if (item is MeleeWeaponData weapon) return WeaponRows(weapon);
        // Slingshot.getHoverBoxText: chạc ná cho biết đang nạp đạn gì.
        if (item is SlingshotData)
            return new List<(Rect, string)> { (AttackIcon, SlingshotPouch.Loaded == null
                ? "Chưa nạp đạn (thả đạn lên để nạp)" : SlingshotPouch.Describe()) };
        var (defense, immunity) = EquipmentEffects.BootsStats(item.itemId);
        if (defense > 0 || immunity > 0)
        {
            var rows = new List<(Rect, string)>();
            if (defense > 0) rows.Add((DefenseIcon, "+" + defense + " Phòng thủ"));
            if (immunity > 0) rows.Add((ImmunityIcon, "+" + immunity + " Kháng"));
            return rows;
        }
        int ring = EquipmentSlots.RingIndex(item.itemId);
        if (ring != 0) return RingRows(ring);
        return FoodRows(item);
    }

    private static List<(Rect, string)> WeaponRows(MeleeWeaponData weapon)
    {
        var rows = new List<(Rect, string)>
        {
            (AttackIcon, $"Sát thương: {weapon.minDamage}-{Mathf.Max(weapon.minDamage, weapon.maxDamage)}")
        };
        // MeleeWeapon.drawTooltip: speed shown in halves, a club's measured from its usual -8.
        int shownSpeed = (int)((weapon.weaponType == MeleeWeaponType.Club ? weapon.speed + 8 : weapon.speed) / 2);
        if (shownSpeed != 0) rows.Add((SpeedIcon, (shownSpeed > 0 ? "+" : "") + shownSpeed + " Tốc độ"));
        if (weapon.addedPrecision > 0) rows.Add((CritChanceIcon, "+" + weapon.addedPrecision + " Chính xác"));
        if (weapon.addedDefense > 0) rows.Add((DefenseIcon, "+" + weapon.addedDefense + " Phòng thủ"));
        rows.Add((CritChanceIcon, $"Tỉ lệ chí mạng: {weapon.critChance * 100f:0.#}%"));
        rows.Add((CritPowerIcon, $"Sát thương chí mạng: x{weapon.critMultiplier:0.##}"));
        if (!Mathf.Approximately(weapon.knockback, 1f)) rows.Add((KnockbackIcon, $"Đẩy lùi: x{weapon.knockback:0.##}"));
        return rows;
    }

    private static List<(Rect, string)> RingRows(int ring)
    {
        var rows = new List<(Rect, string)>();
        switch (ring)
        {
            case 518: rows.Add((MagnetIcon, "+1 ô phạm vi hút")); break;
            case 519: case 888: rows.Add((MagnetIcon, "+2 ô phạm vi hút")); break;
            case 527:
                rows.Add((AttackIcon, "+10% Sát thương"));
                rows.Add((MagnetIcon, "+2 ô phạm vi hút"));
                break;
            case 534: rows.Add((AttackIcon, "+10% Sát thương")); break;
            case 529: rows.Add((KnockbackIcon, "+10% Đẩy lùi")); break;
            case 531: rows.Add((CritChanceIcon, "+10% Tỉ lệ chí mạng")); break;
            case 532: rows.Add((CritPowerIcon, "+10% Sát thương chí mạng")); break;
            case 533: rows.Add((SpeedIcon, "+10% Tốc độ vung vũ khí")); break;
            case 530: rows.Add((CritChanceIcon, "+10% Chính xác")); break;
            case 525: rows.Add((ImmunityIcon, "Hiệu ứng xấu ngắn đi một nửa")); break;
            case 810: rows.Add((DefenseIcon, "+5 Phòng thủ")); break;
            case 887: rows.Add((ImmunityIcon, "+4 Kháng")); break;
            case 859: rows.Add((LuckIcon, "+1 May mắn")); break;
            case 521: rows.Add((AttackIcon, "Hạ quái: có thể +10 Tấn công trong 5 giây")); break;
            case 522: rows.Add((HealthIcon, "Hạ quái: +2 Máu")); break;
            case 523: rows.Add((MoveSpeedIcon, "Hạ quái: +2 Tốc độ trong 3 giây")); break;
            case 862: rows.Add((EnergyIcon, "Hạ quái: +4 Năng lượng")); break;
            case 861: rows.Add((DefenseIcon, "+0,4 giây bất tử sau khi bị đánh")); break;
        }
        return rows.Count > 0 ? rows : null;
    }
}
