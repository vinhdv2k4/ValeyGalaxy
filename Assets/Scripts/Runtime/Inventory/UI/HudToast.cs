using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Game1.hudMessages and HUDMessage: the messages stacked in the bottom left corner. An item message is an
/// icon frame (Cursors 293, 360) with the item's name on a strip after it and its count in tiny digits; a
/// typed message has an icon of its own in the frame; a global message is a plain hover box. The oldest
/// sits lowest, the next ones 112 pixels above each other, and the plain boxes always on top.
/// </summary>
internal sealed class HudToast : MonoBehaviour
{
    // HUDMessage.whatType.
    internal const int Achievement = 1, Quest = 2, Error = 3, Energy = 4, Health = 5, Screenshot = 6;
    private const int NoIcon = -1, Plain = 0;

    // HUDMessage: 3500 ms on screen, 5250 ms for a typed message; then transparency falls by 0.02 a tick.
    private const float Lifetime = 3500f, TypedLifetime = 5250f, FadePerSecond = 0.02f * 60f;
    private const float Spacing = 112f, GlobalTextWidth = 384f;
    private static readonly Rect IconFrame = new(293, 360, 26, 24);
    // HUDMessage.draw: an Object whose sellToStorePrice (one of it) is over 500 gets the gold frame.
    private static readonly Rect ValuableFrame = new(163, 399, 26, 24);
    private static readonly Rect StripSource = new(319, 360, 1, 24);
    private static readonly Rect StripEnd = new(323, 360, 6, 24);
    private static readonly Rect ScreenshotIcon = new(96, 32, 16, 16); // Cursors2
    // The icon and the point of it that sits in the middle of the slot.
    private static readonly Dictionary<int, (Rect Source, Vector2 Origin)> Icons = new()
    {
        [Achievement] = (new(294, 392, 16, 16), new(8f, 8f)),
        [Quest] = (new(403, 496, 5, 14), new(3f, 7f)),
        [Error] = (new(268, 470, 16, 16), new(8f, 8f)),
        [Energy] = (new(0, 411, 16, 16), new(8f, 8f)),
        [Health] = (new(16, 411, 16, 16), new(8f, 8f))
    };

    private sealed class Entry
    {
        public ItemData Item;
        public int Count, Type;
        public string Text;
        public float TimeLeft, Alpha = 1f;
    }

    private static HudToast instance;
    private readonly List<Entry> entries = new();

    /// <summary>An item received (HUDMessage(type, number, add, colour, item)): more of it adds to the count on screen.</summary>
    internal static void ShowItem(ItemData item, int amount)
    {
        if (item == null || amount <= 0) return;
        EnsureInstance();
        // The merge goes by name (HUDMessage.type), so silver and plain parsnips count together.
        Entry shown = instance.entries.Find(entry => entry.Item != null && entry.Item.displayName == item.displayName);
        if (shown == null)
        {
            Add(new Entry { Item = item, Count = amount, Text = item.displayName, TimeLeft = Lifetime });
            return;
        }
        shown.Count += amount;
        shown.TimeLeft = Lifetime;
        shown.Alpha = 1f;
    }

    /// <summary>Game1.showGlobalMessage: a plain hover box; the same text again is another box.</summary>
    internal static void Show(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        Add(new Entry { Text = text, Type = NoIcon, TimeLeft = Lifetime });
    }

    /// <summary>HUDMessage(message, colour, timeLeft): the icon frame left empty.</summary>
    internal static void ShowPlain(string text)
    {
        if (!string.IsNullOrEmpty(text)) Add(new Entry { Text = text, Type = Plain, TimeLeft = Lifetime });
    }

    /// <summary>HUDMessage(message, whatType); the same one again starts over, achievements excepted.</summary>
    internal static void ShowTyped(string text, int type)
    {
        if (string.IsNullOrEmpty(text)) return;
        EnsureInstance();
        Entry shown = type == Achievement ? null : instance.entries.Find(entry => entry.Item == null && entry.Type == type && entry.Text == text);
        if (shown == null)
        {
            Add(new Entry { Text = text, Type = type, TimeLeft = TypedLifetime });
            return;
        }
        shown.TimeLeft = TypedLifetime;
        shown.Alpha = 1f;
    }

    private const string InventoryFull = "Túi đồ đã đầy";

    /// <summary>Game1.showRedMessage: the red X and "cancel", but no sound when the bag is full.</summary>
    internal static void ShowError(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        ShowTyped(text, Error);
        if (!text.StartsWith(InventoryFull, System.StringComparison.Ordinal)) GameAudio.Play("cancel");
    }

    /// <summary>No message is up (Game1.hudMessages.Count == 0), for the messages shown only then.</summary>
    internal static bool IsEmpty => instance == null || instance.entries.Count == 0;

    private static void Add(Entry entry)
    {
        EnsureInstance();
        List<Entry> entries = instance.entries;
        entries.Add(entry);
        // addHUDMessage walks back over the list and moves every plain box it meets to the end.
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            Entry moved = entries[i];
            if (moved.Type != NoIcon || moved.Item != null) continue;
            entries.RemoveAt(i);
            entries.Add(moved);
        }
    }

    private static void EnsureInstance()
    {
        if (instance != null) return;
        var go = new GameObject("HUD Toasts");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<HudToast>();
    }

    private void Update()
    {
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            Entry entry = entries[i];
            entry.TimeLeft -= Time.unscaledDeltaTime * 1000f;
            if (entry.TimeLeft >= 0f) continue;
            entry.Alpha -= FadePerSecond * Time.unscaledDeltaTime;
            if (entry.Alpha < 0f) entries.RemoveAt(i);
        }
    }

    // Game1._draw shows the messages even during events and with the HUD hidden (F4).
    private void OnGUI()
    {
        GUI.depth = HudCanvas.MessageDepth;
        if (entries.Count == 0 || Event.current.type != EventType.Repaint) return;
        Matrix4x4 old = HudCanvas.Begin(HudCanvas.MessageDepth);
        Color previous = GUI.color;
        // Narrow windows lift the messages clear of the toolbar.
        bool narrow = HudCanvas.Width < 1400f;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            float bottom = HudCanvas.Height - (i + 1) * Spacing;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(entry.Alpha));
            if (entry.Item == null && entry.Type == NoIcon) DrawGlobal(entry, bottom - (narrow ? 64f : 0f));
            else DrawFramed(entry, new Vector2(16f, bottom - 64f - (narrow ? 48f : 0f)));
        }
        GUI.color = previous;
        HudCanvas.End(old);
    }

    private static void DrawFramed(Entry entry, Vector2 at)
    {
        float alpha = Mathf.Clamp01(entry.Alpha);
        var white = new Color(1f, 1f, 1f, alpha);
        float textWidth = GameText.Measure(entry.Text, GameText.Face.Small);
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x, at.y, 104f, 96f),
            entry.Item != null && ItemCatalogInfo.SellPrice(entry.Item.itemId) > 500 ? ValuableFrame : IconFrame, white);
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x + 104f, at.y, textWidth, 96f), StripSource, white);
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x + 104f + textWidth, at.y, 24f, 96f), StripEnd, white);

        // The icon shrinks into place as the message appears.
        float swell = Mathf.Max(0f, (entry.TimeLeft - 3000f) / 900f);
        Vector2 slot = at + new Vector2(16f, 16f);
        if (entry.Item != null) ItemMenuDrawing.Draw(slot, entry.Item, entry.Count, 1f + swell, alpha, details: false);
        else if (entry.Type == Screenshot) DrawIcon(slot, FarmRanchAssets.Instance != null ? FarmRanchAssets.Instance.cursors2 : null,
            ScreenshotIcon, new Vector2(8f, 8f), 4f + swell);
        else if (Icons.TryGetValue(entry.Type, out var icon)) DrawIcon(slot, StardewUiAtlas.Cursors, icon.Source, icon.Origin, 4f + swell);

        if (entry.Count > 1) ItemMenuDrawing.DrawTinyDigits(entry.Count, slot + new Vector2(51f, 51f), 3f, white);
        GameText.Draw(new Rect(slot.x + 83f, slot.y + 18f, textWidth + 8f, 40f), entry.Text, GameText.Face.Small,
            new Color(GameText.TextColor.r, GameText.TextColor.g, GameText.TextColor.b, alpha), leftShadow: true);
    }

    private static void DrawIcon(Vector2 slot, Texture2D sheet, Rect source, Vector2 origin, float scale)
    {
        if (sheet == null) return;
        GUI.DrawTextureWithTexCoords(new Rect(slot.x + 32f - origin.x * scale, slot.y + 32f - origin.y * scale,
            source.width * scale, source.height * scale), sheet, StardewUiAtlas.ToUv(source, sheet.width, sheet.height));
    }

    /// <summary>HUDMessage.noIcon: IClickableMenu.drawHoverText in the dialogue font, wrapped at 384 px, at the left edge.</summary>
    private static void DrawGlobal(Entry entry, float bottom)
    {
        string text = string.Join("\n", GameText.Wrap(entry.Text, GlobalTextWidth, GameText.Face.Dialogue));
        Vector2 size = GameText.HoverSize(text, GameText.Face.Dialogue);
        // The text's own height is taken off its place, and the box is kept on the screen.
        float y = Mathf.Min(bottom - 21f - (size.y - 40f), HudCanvas.Height - size.y);
        GameText.DrawHoverBox(new Rect(16f, y, size.x, size.y), text, GameText.Face.Dialogue, Mathf.Clamp01(entry.Alpha));
    }
}
