using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Game1.hudMessages: the small messages stacked in the bottom-left corner. An item message is
/// an icon frame (Cursors 293, 360) with the item's name on a strip after it and its count in
/// tiny digits on the icon; a message without an icon is a plain hover box. The oldest message
/// sits lowest and newer ones stack above it, 112 pixels apart.
/// </summary>
internal sealed class HudToast : MonoBehaviour
{
    // HUDMessage: 3500 ms on screen (5250 ms for a typed message such as showRedMessage's), then
    // transparency falls by 0.02 a tick.
    private const float Lifetime = 3.5f, TypedLifetime = 5.25f, FadeSeconds = 50f / 60f;
    // HUDMessage.draw's whatType 3 (Game1.showRedMessage): the red X.
    private static readonly Rect ErrorIcon = new(268, 470, 16, 16);
    private const float Spacing = 112f;
    private static readonly Rect IconFrame = new(293, 360, 26, 24);
    // HUDMessage.draw: an Object whose sellToStorePrice (one of it) is over 500 gets the gold frame.
    private static readonly Rect ValuableFrame = new(163, 399, 26, 24);
    private static readonly Rect StripSource = new(319, 360, 1, 24);
    private static readonly Rect StripEnd = new(323, 360, 6, 24);

    private sealed class Entry
    {
        public string ItemId;
        public int Count;
        public string Text;
        public Sprite Icon;
        public float ShownAt;
        public bool Error;
        public float Lifetime => Error ? TypedLifetime : HudToast.Lifetime;
    }

    private static HudToast instance;
    private readonly List<Entry> entries = new();

    /// <summary>An item picked up; more of the same item adds to its count and shows it again.</summary>
    internal static void ShowItem(ItemData item, int amount)
    {
        if (item == null || amount <= 0) return;
        EnsureInstance();
        foreach (Entry entry in instance.entries)
        {
            if (entry.ItemId != item.itemId) continue;
            entry.Count += amount;
            entry.ShownAt = Time.unscaledTime;
            return;
        }
        Add(new Entry { ItemId = item.itemId, Count = amount, Text = item.displayName, Icon = item.GetIcon() });
    }

    /// <summary>A message, with an icon in the frame or (no icon) as a plain box; the same icon's message is replaced.</summary>
    internal static void Show(string text, Sprite icon)
    {
        if (string.IsNullOrEmpty(text)) return;
        EnsureInstance();
        foreach (Entry entry in instance.entries)
        {
            if (entry.ItemId != null || entry.Error || (icon != null ? entry.Icon != icon : entry.Text != text)) continue;
            entry.Text = text;
            entry.ShownAt = Time.unscaledTime;
            return;
        }
        Add(new Entry { Text = text, Icon = icon });
    }

    /// <summary>Game1.showRedMessage: a HUDMessage of whatType 3, the red X in the icon frame.</summary>
    internal static void ShowError(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        EnsureInstance();
        foreach (Entry entry in instance.entries)
        {
            if (!entry.Error || entry.Text != text) continue;
            entry.ShownAt = Time.unscaledTime;
            return;
        }
        Add(new Entry { Text = text, Error = true });
    }

    /// <summary>No message is up (Game1.hudMessages.Count == 0), for the messages shown only then.</summary>
    internal static bool IsEmpty => instance == null ||
        instance.entries.TrueForAll(entry => Time.unscaledTime - entry.ShownAt >= entry.Lifetime + FadeSeconds);

    private static void Add(Entry entry)
    {
        entry.ShownAt = Time.unscaledTime;
        instance.entries.Add(entry);
        if (instance.entries.Count > 5) instance.entries.RemoveAt(0);
    }

    private static void EnsureInstance()
    {
        if (instance != null) return;
        var go = new GameObject("HUD Toasts");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<HudToast>();
    }

    private void OnGUI()
    {
        entries.RemoveAll(entry => Time.unscaledTime - entry.ShownAt >= entry.Lifetime + FadeSeconds);
        if (entries.Count == 0 || Event.current.type != EventType.Repaint) return;
        GUI.depth = -40;
        float scale = Mathf.Clamp(Screen.height / 720f, 0.6f, 1.5f);
        Matrix4x4 old = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float width = Screen.width / scale, bottom = Screen.height / scale;
        Color previous = GUI.color;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            float age = Time.unscaledTime - entry.ShownAt;
            float alpha = Mathf.Clamp01(1f - (age - entry.Lifetime) / FadeSeconds);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            // Narrow windows lift the messages clear of the toolbar.
            float lift = width < 1400f ? 48f : 0f;
            if (entry.Icon != null || entry.Error) DrawItemMessage(entry, new Vector2(16f, bottom - (i + 1) * Spacing - 64f - lift), age, alpha);
            else DrawTextMessage(entry.Text, bottom - (i + 1) * Spacing - lift, alpha);
        }
        GUI.color = previous;
        GUI.matrix = old;
    }

    private static void DrawItemMessage(Entry entry, Vector2 at, float age, float alpha)
    {
        float textWidth = GameText.Measure(entry.Text, GameText.Face.Small);
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x, at.y, 104f, 96f),
            entry.ItemId != null && ItemCatalogInfo.SellPrice(entry.ItemId) > 500 ? ValuableFrame : IconFrame);
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x + 104f, at.y, textWidth, 96f), StripSource);
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x + 104f + textWidth, at.y, 24f, 96f), StripEnd);

        // The icon swells as the message appears: 1 + (timeLeft - 3000) / 900.
        float swell = 1f + Mathf.Max(0f, (0.5f - age) / 0.9f);
        float size = 64f * swell;
        var slot = new Rect(at.x + 16f, at.y + 16f, 64f, 64f);
        var icon = new Rect(slot.center.x - size / 2f, slot.center.y - size / 2f, size, size);
        if (entry.Icon == null)
        {
            StardewUiAtlas.DrawCursorsSprite(icon, ErrorIcon, new Color(1f, 1f, 1f, alpha));
            GameText.Draw(new Rect(at.x + 99f, at.y + 34f, textWidth + 8f, 40f), entry.Text, GameText.Face.Small,
                new Color(GameText.TextColor.r, GameText.TextColor.g, GameText.TextColor.b, alpha));
            return;
        }
        Rect source = entry.Icon.textureRect;
        Texture2D texture = entry.Icon.texture;
        GUI.DrawTextureWithTexCoords(icon, texture, new Rect(source.x / texture.width, source.y / texture.height,
            source.width / texture.width, source.height / texture.height));
        // HUDMessage.draw: the count in tiny digits (3x, 15 px apart), left-aligned 51 px into the icon slot.
        if (entry.Count > 1)
        {
            string digits = entry.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            for (int d = 0; d < digits.Length; d++)
                StardewUiAtlas.DrawCursorsSprite(new Rect(slot.x + 51f + d * 15f, slot.y + 51f, 15f, 21f),
                    StardewUiAtlas.TinyDigitSource(digits[d]), new Color(1f, 1f, 1f, alpha));
        }

        GameText.Draw(new Rect(at.x + 99f, at.y + 34f, textWidth + 8f, 40f), entry.Text, GameText.Face.Small,
            new Color(GameText.TextColor.r, GameText.TextColor.g, GameText.TextColor.b, alpha));
    }

    /// <summary>HUDMessage.noIcon: IClickableMenu.drawHoverText at the left edge.</summary>
    private static void DrawTextMessage(string text, float bottom, float alpha)
    {
        float textWidth = GameText.Measure(text, GameText.Face.Dialogue);
        float textHeight = GameText.LineHeight(GameText.Face.Dialogue);
        var box = new Rect(16f, bottom - 21f - textHeight - 32f, textWidth + 40f, textHeight + 40f);
        StardewUiAtlas.DrawTextureBox(box, StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect,
            new Color(1f, 1f, 1f, alpha), 1f);
        GameText.Draw(new Rect(box.x + 20f, box.y + 20f, textWidth + 4f, textHeight), text, GameText.Face.Dialogue,
            new Color(GameText.TextColor.r, GameText.TextColor.g, GameText.TextColor.b, alpha));
    }
}
