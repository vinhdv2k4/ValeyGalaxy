using System;
using UnityEngine;

/// <summary>
/// Draws the Latin font atlas using an 8x16 glyph grid.
/// Mirrors character offsets,
/// baseline alignment, kerning, and 3x integer pixel scaling.
/// </summary>
internal static class NpcBitmapText
{
    public const int GlyphWidth = 8;
    public const int GlyphHeight = 16;
    public const float DefaultScale = 3.0f;
    private const int LineStep = 18;
    private const int VietnameseGlyphHeight = 22;
    private const int VietnameseTopPadding = 4;
    private const int JunimoRows = 14;
    // Vietnamese character mapping.
    private const string VietnameseGlyphs =
        "àáảãạăằắẳẵặâầấẩẫậÀÁẢÃẠĂẰẮẲẴẶÂẦẤẨẪẬ" +
        "èéẻẽẹêềếểễệÈÉẺẼẸÊỀẾỂỄỆìíỉĩịÌÍỈĨỊ" +
        "òóỏõọôồốổỗộơờớởỡợÒÓỎÕỌÔỒỐỔỖỘƠỜỚỞỠỢ" +
        "ùúủũụưừứửữựÙÚỦŨỤƯỪỨỬỮỰỳýỷỹỵỲÝỶỸỴđĐ";
    private static Texture2D vietnameseAtlas;

    private static Texture2D VietnameseAtlas =>
        vietnameseAtlas != null ? vietnameseAtlas :
            vietnameseAtlas = Resources.Load<Texture2D>("Fonts/VietnameseSpriteText");

    internal static bool CanDraw(Texture2D atlas, string value)
    {
        if (atlas == null) return false;
        int glyphCount = (atlas.width / GlyphWidth) * (atlas.height / GlyphHeight);
        foreach (char character in value)
        {
            if (character is '\r' or '\n' or '^') continue;
            if (VietnameseGlyphs.IndexOf(character) >= 0 && VietnameseAtlas != null) continue;
            int glyph = GlyphIndex(character);
            if (glyph < 0 || glyph >= glyphCount) return false;
        }
        return true;
    }

    /// <summary>SpriteText.getWidthOfString: the widest line, each letter shifted by its own offset and the one before it.</summary>
    public static float GetStringWidth(string value, float scale = DefaultScale)
    {
        if (string.IsNullOrEmpty(value)) return 0f;
        int width = 0, widest = 0;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '\r') continue;
            if (IsBreak(c)) { width = 0; continue; }
            width += GlyphWidth + WidthOffset(c) + (i > 0 ? WidthOffset(value[i - 1]) : 0);
            widest = Mathf.Max(widest, width);
        }
        return widest * scale;
    }

    /// <param name="visibleCount">SpriteText's characterPosition: only the first characters are drawn; the lines are
    /// broken for the whole string, so no word jumps while it is typed.</param>
    /// <param name="junimo">junimoText: the Junimos' own signs, fourteen rows further down; they have none for Vietnamese letters.</param>
    public static void Draw(Texture2D atlas, Rect bounds, string value, float scale = DefaultScale, bool centered = false,
        int visibleCount = int.MaxValue, bool junimo = false)
    {
        if (atlas == null || string.IsNullOrEmpty(value)) return;
        Layout(atlas, bounds, value, scale, centered, visibleCount, junimo);
    }

    /// <summary>SpriteText.getHeightOfString.</summary>
    internal static float MeasureWrappedHeight(string value, float width, float scale)
    {
        if (string.IsNullOrEmpty(value)) return 0f;
        int lines = Layout(null, new Rect(0f, 0f, width, float.PositiveInfinity), value, scale, false);
        return (GlyphHeight + (lines - 1) * LineStep) * scale;
    }

    /// <summary>SpriteText.getSubstringBeyondHeight: what does not fit any more, from the space before it; else "".</summary>
    internal static string BeyondHeight(string value, float width, float height, float scale = DefaultScale)
    {
        float x = 0f, y = 0f;
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '\r') continue;
            if (IsBreak(value[i]))
            {
                y += LineStep * scale;
                x = 0f;
                continue;
            }
            if (i > 0) x += (GlyphWidth + WidthOffset(value[i]) + WidthOffset(value[i - 1])) * scale;
            if (NextSpace(value, i, x, scale) >= width)
            {
                y += LineStep * scale;
                x = 0f;
            }
            if (y < height - GlyphHeight * scale * 2f) continue;
            int space = value.LastIndexOf(' ', i);
            return value.Substring(space >= 0 ? space : i);
        }
        return "";
    }

    private static bool IsBreak(char c) => c is '^' or '\n';

    /// <summary>SpriteText.positionOfNextSpace: where the word begun or gone on with at <paramref name="index"/> ends.</summary>
    private static float NextSpace(string value, int index, float x, float scale)
    {
        for (int i = index; i < value.Length && value[i] != ' ' && !IsBreak(value[i]); i++)
            x += (GlyphWidth + WidthOffset(value[i]) + WidthOffset(value[Mathf.Max(0, i - 1)])) * scale;
        return x;
    }

    private static int Layout(Texture2D atlas, Rect bounds, string value, float scale, bool centered,
        int visibleCount = int.MaxValue, bool junimo = false)
    {
        float lineHeight = LineStep * scale;
        float lineStart = centered ? Mathf.Max(0f, (bounds.width - GetStringWidth(value, scale)) * 0.5f) : 0f;
        float x = lineStart, y = 0f;
        int lines = 1;
        for (int i = 0; i < value.Length; i++)
        {
            char character = value[i];
            if (character == '\r') continue;
            if (IsBreak(character))
            {
                x = lineStart;
                y += lineHeight;
                lines++;
                continue;
            }
            // A word that would reach the edge starts the next line; one longer than a whole line is cut where it ends.
            bool inWord = i > 0 && value[i - 1] != ' ' && !IsBreak(value[i - 1]);
            if (!centered && x > 0f && NextSpace(value, i, x, scale) >= bounds.width &&
                (!inWord || character == ' ' || x + GlyphWidth * scale >= bounds.width))
            {
                x = 0f;
                y += lineHeight;
                lines++;
                if (character == ' ') continue;
            }
            if (y > 0f && y + GlyphHeight * scale > bounds.height) break;
            if (atlas != null && i < visibleCount) DrawGlyph(atlas, character, bounds.x + x, bounds.y + y, scale, junimo);
            x += (GlyphWidth + WidthOffset(character) + (i + 1 < value.Length ? WidthOffset(value[i + 1]) : 0)) * scale;
        }
        return lines;
    }

    private static void DrawGlyph(Texture2D atlas, char character, float x, float y, float scale, bool junimo)
    {
        int vietnameseIndex = junimo ? -1 : VietnameseGlyphs.IndexOf(character);
        Texture2D supplement = vietnameseIndex >= 0 ? VietnameseAtlas : null;
        Texture2D sheet = supplement != null ? supplement : atlas;
        int cellHeight = supplement != null ? VietnameseGlyphHeight : GlyphHeight;
        int cols = sheet.width / GlyphWidth;
        int glyph = supplement != null ? vietnameseIndex : GlyphIndex(character);
        if (glyph < 0 || glyph >= cols * (sheet.height / cellHeight))
            glyph = '?' - 32;
        if (junimo) glyph += JunimoRows * cols;

        // Uppercase vertical baseline offset.
        bool isUpper = !junimo && (char.IsUpper(character) || character == 'ß');
        float yOffset = (isUpper ? -4f : -1f) * scale;
        if (character == 'Ç') yOffset += 2f * scale;
        if (supplement != null) yOffset -= VietnameseTopPadding * scale;

        int col = glyph % cols;
        int row = glyph / cols;
        var screenRect = new Rect(x, y + yOffset, GlyphWidth * scale, cellHeight * scale);
        var uvRect = new Rect((float)(col * GlyphWidth) / sheet.width,
            1f - (float)((row + 1) * cellHeight) / sheet.height,
            (float)GlyphWidth / sheet.width, (float)cellHeight / sheet.height);
        GUI.DrawTextureWithTexCoords(screenRect, sheet, uvRect, true);
    }

    private static int GlyphIndex(char character)
    {
        switch (character)
        {
            case 'Œ': return 96;
            case 'œ': return 97;
            case 'İ': return 98;
            case 'ı': return 99;
            case 'Ş': return 100;
            case 'ş': return 101;
            case 'Ğ': return 102;
            case 'ğ': return 103;
            case '’': return 104;
            case 'Ő': return 105;
            case 'ő': return 106;
            case 'Ű': return 107;
            case 'ű': return 108;
            // Further on in the sheet, and the marks it has no picture of.
            case '–': return 464;
            case '—': return 465;
            case '·': return '-' - 32;
            case '✓': return '*' - 32;
            case '→': return '>' - 32;
            case '♡': return '<' - 32;
            default: return character - 32;
        }
    }

    public static int WidthOffset(char character)
    {
        switch (character)
        {
            case '!':
            case 'j':
            case 'l':
            case '¡':
            case 'i':
            case 'ì':
            case 'í':
            case 'ỉ':
            case 'ĩ':
            case 'ị':
            case 'î':
            case 'ï':
            case 'ı':
                return -1;
            case ',':
            case '.':
                return -2;
            case '$':
                return 1;
            default:
                return 0;
        }
    }
}
