using UnityEngine;

/// <summary>SpriteText: the bold font at a zoom of 3 with its text 4 px under the given place, and its scroll.</summary>
internal static class SpriteText
{
    internal const float Zoom = 3f;

    internal static float Width(string text) => NpcBitmapText.GetStringWidth(text, Zoom);

    /// <summary>drawString, on one line; <paramref name="tint"/> fades or shades the font's own brown.</summary>
    internal static void Draw(string text, float x, float y, Color? tint = null)
    {
        Texture2D font = StardewUiAtlas.FontBold;
        if (font == null || Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
        Color previous = GUI.color;
        if (tint.HasValue) GUI.color = tint.Value;
        NpcBitmapText.Draw(font, new Rect(x, y + 4f, Width(text) + 8f, 80f), text, Zoom);
        GUI.color = previous;
    }

    internal static void DrawCentered(string text, float centerX, float y, Color? tint = null) =>
        Draw(text, centerX - Width(text) / 2f, y, tint);

    /// <summary>drawStringWithScrollBackground (scroll type 0) at the text's own corner.</summary>
    internal static void DrawScroll(string text, float x, float y, float width = 0f)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
        float textWidth = Width(text);
        if (width < textWidth) width = textWidth;
        StardewUiAtlas.DrawCursorsSprite(new Rect(x - 48f, y - 8f, 48f, 72f), new Rect(325, 318, 12, 18));
        StardewUiAtlas.DrawCursorsSprite(new Rect(x, y - 8f, width, 72f), new Rect(337, 318, 1, 18));
        StardewUiAtlas.DrawCursorsSprite(new Rect(x + width, y - 8f, 48f, 72f), new Rect(338, 318, 12, 18));
        Draw(text, x + (width - textWidth) / 2f, y);
    }

    /// <summary>drawStringWithScrollCenteredAt.</summary>
    internal static void DrawScrollCentered(string text, float centerX, float y, float width = 0f)
    {
        if (!string.IsNullOrEmpty(text)) DrawScroll(text, centerX - Mathf.Max(width, Width(text)) / 2f, y, width);
    }
}
