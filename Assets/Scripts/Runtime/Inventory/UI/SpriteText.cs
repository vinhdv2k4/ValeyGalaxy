using UnityEngine;

/// <summary>SpriteText: the bold font at a zoom of 3 with its text 4 px under the given place, and its scroll.</summary>
internal static class SpriteText
{
    internal const float Zoom = 3f;

    internal static float Width(string text) => NpcBitmapText.GetStringWidth(text, Zoom);

    private static Texture2D colored;

    /// <summary>
    /// drawString without a width, on one line; <paramref name="tint"/> fades or shades the font's own brown. The
    /// original takes the width up to the window's edge, finds it 4 px too much and moves the text 4 px to the left.
    /// </summary>
    internal static void Draw(string text, float x, float y, Color? tint = null) => DrawExact(text, x - 4f, y, tint);

    private static void DrawExact(string text, float x, float y, Color? tint = null)
    {
        Texture2D font = StardewUiAtlas.FontBold;
        if (font == null || Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
        Color previous = GUI.color;
        if (tint.HasValue) GUI.color = tint.Value;
        NpcBitmapText.Draw(font, new Rect(x, y + 4f, Width(text) + 8f, 80f), text, Zoom);
        GUI.color = previous;
    }

    /// <summary>drawString with junimoText: the same letters in the Junimos' signs, broken at a width.</summary>
    internal static void DrawJunimo(string text, float x, float y, float width, float alpha)
    {
        Texture2D font = StardewUiAtlas.FontBold;
        if (font == null || Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
        Color previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        NpcBitmapText.Draw(font, new Rect(x, y + 4f, width, 9999f), text, Zoom, junimo: true);
        GUI.color = previous;
    }

    /// <summary>drawString in one of the colourable font's own inks.</summary>
    internal static void DrawInk(string text, float x, float y, Color ink)
    {
        if (colored == null) colored = Resources.Load<Texture2D>("Fonts/font_colored");
        if (colored == null || Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
        Color previous = GUI.color;
        GUI.color = ink;
        NpcBitmapText.Draw(colored, new Rect(x, y + 4f, Width(text) + 8f, 80f), text, Zoom);
        GUI.color = previous;
    }

    internal static void DrawCentered(string text, float centerX, float y, Color? tint = null) =>
        Draw(text, centerX - (int)Width(text) / 2, y, tint);

    /// <summary>
    /// drawStringWithScrollBackground (scroll type 0) at the text's own corner; a width is that of a placeholder, or of a
    /// centred scroll.
    /// </summary>
    internal static void DrawScroll(string text, float x, float y, float width = 0f, bool centered = false)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
        float textWidth = Width(text);
        bool wide = width > 0f;
        if (width < textWidth) width = textWidth;
        // Without a width of its own the scroll is 4 px to the left; a centred text is not.
        if (!wide || !centered) x -= 4f;
        StardewUiAtlas.DrawCursorsSprite(new Rect(x - 48f, y - 8f, 48f, 72f), new Rect(325, 318, 12, 18));
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y - 8f, width, 72f), new Rect(337, 318, 1, 18));
        StardewUiAtlas.DrawCursorsSprite(new Rect(x + width, y - 8f, 48f, 72f), new Rect(338, 318, 12, 18));
        DrawExact(text, centered ? x + (width - textWidth) / 2f + (wide ? 0f : 4f) : x, y + 4f);
    }

    /// <summary>drawStringWithScrollCenteredAt.</summary>
    internal static void DrawScrollCentered(string text, float centerX, float y, float width = 0f)
    {
        if (!string.IsNullOrEmpty(text)) DrawScroll(text, centerX - (int)Mathf.Max(width, Width(text)) / 2, y, width, true);
    }

    /// <summary>drawString with scroll type 2, the dark plaque of the mine's floor number, in the colourable font.</summary>
    internal static void DrawPlaque(string text, float x, float y, Color ink)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
        float width = Width(text);
        x -= 4f;
        StardewUiAtlas.DrawCursorsSprite(new Rect(x - 12f, y - 8f, 12f, 68f), StardewUiAtlas.MineLevelPlaqueLeft);
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y - 8f, width + 4f, 68f), StardewUiAtlas.MineLevelPlaqueMid);
        StardewUiAtlas.DrawCursorsSprite(new Rect(x + width + 4f, y - 8f, 12f, 68f), StardewUiAtlas.MineLevelPlaqueRight);
        if (colored == null) colored = Resources.Load<Texture2D>("Fonts/font_colored");
        if (colored == null) return;
        Color previous = GUI.color;
        GUI.color = ink;
        NpcBitmapText.Draw(colored, new Rect(x, y + 8f, width + 8f, 80f), text, Zoom);
        GUI.color = previous;
    }

    /// <summary>
    /// drawStringWithScrollCenteredAt with scroll type 1, the bubble of somebody speaking in the world: kept 28 px
    /// inside the map's sides, with its tail under <paramref name="centerX"/>. Colours are SpriteText's, -1 its own brown.
    /// </summary>
    internal static void DrawBubble(string text, float centerX, float y, float alpha, int color, float mapLeft, float mapRight,
        bool junimo = false)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
        int width = (int)Width(text);
        float x = centerX - width / 2, tail = x + width / 2;
        x = Mathf.Max(x, mapLeft + 28f);
        x = Mathf.Min(x, mapRight - 28f - width);
        if (tail < x) x = tail;
        if (tail > x + width - 24f) x = tail - width + 24f;
        y += 4f;
        var faded = new Color(1f, 1f, 1f, alpha);
        StardewUiAtlas.DrawCursorsSprite(new Rect(x - 28f, y - 12f, 28f, 68f), new Rect(324, 299, 7, 17), faded);
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y - 12f, width, 68f), new Rect(331, 299, 1, 17), faded);
        StardewUiAtlas.DrawCursorsSprite(new Rect(x + width, y - 12f, 28f, 68f), new Rect(332, 299, 7, 17), faded);
        StardewUiAtlas.DrawCursorsSprite(new Rect(tail, y + 52f, 24f, 20f), new Rect(341, 308, 6, 5), faded);
        Texture2D font = StardewUiAtlas.FontBold;
        Color ink = Color.white;
        if (color != -1)
        {
            if (colored == null) colored = Resources.Load<Texture2D>("Fonts/font_colored");
            if (colored != null) font = colored;
            ink = ColorOf(color);
        }
        if (font == null) return;
        Color previous = GUI.color;
        GUI.color = new Color(ink.r, ink.g, ink.b, alpha);
        NpcBitmapText.Draw(font, new Rect(x, y + 4f, width * 2f, 80f), text, Zoom, junimo: junimo);
        GUI.color = previous;
    }

    /// <summary>getColorFromIndex.</summary>
    private static Color ColorOf(int index) => index switch
    {
        1 => new Color32(135, 206, 235, 255),
        2 => new Color32(255, 0, 0, 255),
        3 => new Color32(110, 43, 255, 255),
        4 => Color.white,
        5 => new Color32(255, 69, 0, 255),
        6 => new Color32(50, 205, 50, 255),
        7 => new Color32(0, 255, 255, 255),
        8 => new Color32(60, 60, 60, 255),
        _ => Color.black
    };
}
