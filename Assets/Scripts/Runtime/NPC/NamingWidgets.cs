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
    // doneNamingButton and randomButton; the dice's own bounds are as large as the OK button's.
    private static readonly MenuComponent Ok = new(new Rect(0f, 0f, 64f, 64f), new Rect(128, 256, 64, 64), 1f);
    private static readonly MenuComponent Dice = new(new Rect(0f, 0f, 64f, 64f), new Rect(381, 361, 10, 10));
    private static readonly MenuTicks OkClock = new(), DiceClock = new();

    /// <summary>
    /// TextBox.Draw with no texture: Game1.drawDialogueBox(X - 32, Y - 102, Width + 80, 192), whose frame
    /// starts 64 px lower; the text at (X + 16, Y + 8) in dialogueFont, cut from the front when too
    /// wide, and a blinking caret while it has the keyboard.
    /// </summary>
    internal static void DrawTextBox(float boxX, float boxY, string text, bool selected = true)
    {
        StardewUiAtlas.DrawGameMenuFrame(new Rect(boxX - 32f, boxY - 38f, BoxWidth + 80f, 128f));
        string shown = text ?? "";
        while (shown.Length > 0 && GameText.Measure(shown, GameText.Face.Dialogue) > BoxWidth) shown = shown[1..];
        GameText.DrawAt(new Vector2(boxX + 16f, boxY + 8f), shown, GameText.Face.Dialogue);
        if (!selected || Time.unscaledTime % 1f < 0.5f || Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        GUI.color = GameText.TextColor;
        GUI.DrawTexture(new Rect(boxX + 18f + GameText.Measure(shown, GameText.Face.Dialogue), boxY + 8f, 4f, 32f),
            Texture2D.whiteTexture);
        GUI.color = previous;
    }

    /// <summary>The OK button, growing to 1.1 by 0.05 a tick under the mouse; true when clicked.</summary>
    internal static bool OkButton(float boxX, float boxY, bool enabled = true) =>
        Button(Ok, new Vector2(boxX + BoxWidth + 36f, boxY - 8f), OkClock.Next(), 0.1f, 0.05f, enabled);

    /// <summary>The dice, growing to 4.5 by 0.04 a tick under the mouse; true when clicked (plays "drumkit6").</summary>
    internal static bool DiceButton(float boxX, float boxY, bool enabled = true)
    {
        if (!Button(Dice, new Vector2(boxX + BoxWidth + 104f, boxY + 4f), DiceClock.Next(), 0.5f, 0.04f, enabled)) return false;
        Dice.Scale = Dice.BaseScale;
        GameAudio.Play("drumkit6");
        return true;
    }

    /// <summary>TextBox.RecieveTextInput / Backspace from IMGUI key events.</summary>
    internal static void Type(ref string text, GameText.Face face = GameText.Face.Dialogue, float width = BoxWidth,
        int maxLength = MaxLength)
    {
        Event current = Event.current;
        if (current.type != EventType.KeyDown) return;
        text ??= "";
        if (current.keyCode == KeyCode.Backspace)
        {
            if (text.Length > 0)
            {
                text = text[..^1];
                GameAudio.Play("tinyWhip");
            }
            current.Use();
        }
        else if (current.character != '\0' && !char.IsControl(current.character) && current.character != '"' &&
                 current.character != '$')
        {
            Append(ref text, current.character, face, width, maxLength);
            current.Use();
        }
    }

    /// <summary>A typed character and its sound; one that no longer fits the box (Width - 21) is dropped.</summary>
    internal static void Append(ref string text, char typed, GameText.Face face = GameText.Face.Dialogue,
        float width = BoxWidth, int maxLength = MaxLength)
    {
        GameAudio.Play(typed switch
        {
            '*' => "hammer",
            '+' => "slimeHit",
            '<' => "crystal",
            '=' => "coin",
            _ => "cowboy_monsterhit"
        });
        if (text.Length < maxLength && GameText.Measure(text + typed, face) <= width - 21f) text += typed;
    }

    internal static bool EnterPressed() => Event.current.type == EventType.KeyDown &&
        Event.current.keyCode is KeyCode.Return or KeyCode.KeypadEnter;

    private static bool Button(MenuComponent button, Vector2 at, float ticks, float most, float step, bool enabled)
    {
        button.Bounds.position = at;
        button.Hover(enabled ? Event.current.mousePosition : new Vector2(-9999f, -9999f), ticks, most, step);
        button.Draw(enabled ? Color.white : new Color(.58f, .58f, .58f));
        return enabled && button.Clicked();
    }
}
