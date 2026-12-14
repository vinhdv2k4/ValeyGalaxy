using UnityEngine;

/// <summary>
/// The pieces NamingMenu and PurchaseAnimalsMenu share: a TextBox drawn without a texture (a
/// dialogue box around it), the OK button (Cursors tile 46) right of it and the dice
/// (381, 361, 10x10 at 4x) that rolls Dialogue.randomName. Coordinates are TextBox.X / Y with the
/// box 256 wide, as both menus place it at (centre - 192, centre).
/// </summary>
internal static class NamingWidgets
{
    internal const float BoxWidth = 256f;
    internal const int MaxLength = 20;
    private static readonly Rect OkSource = new(128, 256, 64, 64);
    private static readonly Rect DiceSource = new(381, 361, 10, 10);

    internal static Rect OkRect(float boxX, float boxY) => new(boxX + BoxWidth + 36f, boxY - 8f, 64f, 64f);
    internal static Rect DiceRect(float boxX, float boxY) => new(boxX + BoxWidth + 104f, boxY + 4f, 40f, 40f);

    /// <summary>
    /// TextBox.Draw with no texture: Game1.drawDialogueBox(X - 32, Y - 102, Width + 80, 192), whose
    /// parchment (fewer than three answers) is (X - 4, Y - 10, Width + 16, 64); the text at
    /// (X + 16, Y + 8) in dialogueFont, cut from the front when too wide, and a blinking caret.
    /// </summary>
    internal static void DrawTextBox(float boxX, float boxY, string text)
    {
        StardewUiAtlas.DrawStardewDialogueBox(new Rect(boxX - 4f, boxY - 10f, BoxWidth + 16f, 64f));
        string shown = text ?? "";
        while (shown.Length > 0 && GameText.Measure(shown, GameText.Face.Dialogue) > BoxWidth) shown = shown[1..];
        GameText.Draw(new Rect(boxX + 16f, boxY + 8f, BoxWidth, 48f), shown, GameText.Face.Dialogue);
        if (Time.unscaledTime % 1f < 0.5f || Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        GUI.color = GameText.TextColor;
        GUI.DrawTexture(new Rect(boxX + 18f + GameText.Measure(shown, GameText.Face.Dialogue), boxY + 8f, 4f, 32f),
            Texture2D.whiteTexture);
        GUI.color = previous;
    }

    /// <summary>The OK button, growing to 1.1x under the mouse; true when clicked.</summary>
    internal static bool OkButton(float boxX, float boxY, bool enabled = true) =>
        Button(OkRect(boxX, boxY), OkSource, 1.1f, enabled);

    /// <summary>The dice, growing under the mouse; true when clicked (plays "drumkit6").</summary>
    internal static bool DiceButton(float boxX, float boxY, bool enabled = true)
    {
        if (!Button(DiceRect(boxX, boxY), DiceSource, 1.125f, enabled)) return false;
        GameAudio.Play("drumkit6");
        return true;
    }

    /// <summary>TextBox.RecieveTextInput / Backspace from IMGUI key events.</summary>
    internal static void Type(ref string text)
    {
        Event current = Event.current;
        if (current.type != EventType.KeyDown) return;
        text ??= "";
        if (current.keyCode == KeyCode.Backspace)
        {
            if (text.Length > 0) text = text[..^1];
            current.Use();
        }
        else if (current.character != '\0' && !char.IsControl(current.character) && current.character != '"' &&
                 current.character != '$' && text.Length < MaxLength)
        {
            text += current.character;
            current.Use();
        }
    }

    internal static bool EnterPressed() => Event.current.type == EventType.KeyDown &&
        Event.current.keyCode is KeyCode.Return or KeyCode.KeypadEnter;

    private static bool Button(Rect rect, Rect source, float hoverScale, bool enabled)
    {
        Event current = Event.current;
        float scale = enabled && rect.Contains(current.mousePosition) ? hoverScale : 1f;
        StardewUiAtlas.DrawCursorsSprite(new Rect(rect.center - rect.size * scale / 2f, rect.size * scale), source,
            enabled ? Color.white : new Color(.58f, .58f, .58f));
        if (!enabled || current.type != EventType.MouseDown || current.button != 0 || !rect.Contains(current.mousePosition))
            return false;
        current.Use();
        return true;
    }
}
