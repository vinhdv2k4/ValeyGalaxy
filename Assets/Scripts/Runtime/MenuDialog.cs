using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// ConfirmationDialog (a question with OK and cancel) and NumberSelectionMenu (the same with a number typed or
/// stepped by two arrows, and what it costs), centred on the screen over half black.
/// </summary>
internal sealed class MenuDialog : MonoBehaviour
{
    private static MenuDialog instance;

    private readonly MenuComponent left = new(new Rect(40f, 0f, 48f, 44f), new Rect(352, 495, 12, 11));
    private readonly MenuComponent right = new(new Rect(296f, 0f, 48f, 44f), new Rect(365, 495, 12, 11));
    private readonly MenuComponent ok = new(new Rect(0f, 0f, 64f, 64f), new Rect(128, 256, 64, 64), 1f);
    private readonly MenuComponent cancel = new(new Rect(0f, 0f, 64f, 64f), new Rect(192, 256, 64, 64), 1f);
    private readonly MenuTicks clock = new();
    private Texture2D box;
    private string message, typed;
    private Action confirmed;
    private Action<int> chosen;
    private Func<long> money;
    private int price, least, most, openedFrame;

    internal static bool IsOpen => instance != null && instance.enabled;
    private bool IsNumber => chosen != null;
    private int Value => int.TryParse(typed, out int value) ? value : 0;

    /// <summary>ConfirmationDialog; cancelling only closes it.</summary>
    internal static void Confirm(string message, Action confirmed) => Open(message).confirmed = confirmed;

    /// <summary>NumberSelectionMenu; a price of -1 shows none. The dialog closes when a number is taken.</summary>
    internal static void AskNumber(string message, Action<int> chosen, int least, int most, int start, int price = -1, Func<long> money = null)
    {
        MenuDialog dialog = Open(message);
        dialog.chosen = chosen;
        dialog.least = least;
        dialog.most = most;
        dialog.price = price;
        dialog.money = money;
        dialog.typed = start.ToString();
    }

    private static MenuDialog Open(string message)
    {
        if (instance == null)
        {
            var host = new GameObject("MenuDialog");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<MenuDialog>();
        }
        instance.message = message;
        instance.confirmed = null;
        instance.chosen = null;
        instance.openedFrame = Time.frameCount;
        instance.enabled = true;
        InputController.SuppressWorldUseAfterModal();
        return instance;
    }

    internal static void Dismiss()
    {
        if (!IsOpen) return;
        instance.enabled = false;
        InputController.SuppressWorldUseAfterModal();
    }

    private static void Cancel()
    {
        GameAudio.Play("bigDeSelect");
        Dismiss();
    }

    private void Accept()
    {
        GameAudio.Play("smallSelect");
        if (!IsNumber)
        {
            Action done = confirmed;
            Dismiss();
            done?.Invoke();
            return;
        }
        int value = Value;
        if (value > most || value < least)
        {
            typed = Mathf.Clamp(value, least, most).ToString();
            return;
        }
        // Event.buyStarTokens takes nothing for none, or for more than the farmer can pay.
        if (value <= 0 || price > 0 && money != null && (long)value * price > money()) return;
        Action<int> take = chosen;
        Dismiss();
        take(value);
    }

    private void Step(int by)
    {
        int next = Value + by;
        if (next < least || next > most || by > 0 && price > 0 && money != null && (long)next * price > money()) return;
        MenuComponent arrow = by < 0 ? left : right;
        arrow.Scale = arrow.BaseScale;
        typed = next.ToString();
        GameAudio.Play("smallSelect");
    }

    private void Update()
    {
        if (Time.frameCount == openedFrame) return;
        Keyboard keyboard = Keyboard.current;
        Gamepad pad = Gamepad.current;
        if (keyboard?.escapeKey.wasPressedThisFrame == true || GameKeys.Pressed(GameKey.Interact) ||
            pad?.buttonEast.wasPressedThisFrame == true)
            Cancel();
        else if (keyboard?.enterKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true) Accept();
        else if (IsNumber && (keyboard?.leftArrowKey.wasPressedThisFrame == true || pad?.dpad.left.wasPressedThisFrame == true)) Step(-1);
        else if (IsNumber && (keyboard?.rightArrowKey.wasPressedThisFrame == true || pad?.dpad.right.wasPressedThisFrame == true)) Step(1);
    }

    private void OnGUI()
    {
        Matrix4x4 previous = HudCanvas.Begin(-61);
        try
        {
            StardewUiAtlas.DrawFade(0.5f);
            var face = GameText.Face.Dialogue;
            float screenWidth = (int)HudCanvas.Width, screenHeight = (int)HudCanvas.Height, textWidth = GameText.Measure(message, face);
            string text = message;
            float width, height, x, y;
            if (IsNumber)
            {
                width = Mathf.Max(textWidth, 600f) + 80f;
                height = GameText.LineHeight(face) + 240f;
                x = screenWidth / 2f - width / 2f;
                y = screenHeight / 2f - height / 2f;
            }
            else
            {
                // A question wider than the screen is broken into lines; the box keeps one line's place.
                if (textWidth + 80f > screenWidth - 64f)
                {
                    var lines = GameText.Wrap(message, screenWidth - 144f, face);
                    text = string.Join("\n", lines);
                    textWidth = screenWidth - 144f;
                }
                height = text.Split('\n').Length * GameText.LineHeight(face);
                x = screenWidth / 2f - textWidth / 2f - 40f;
                y = screenHeight / 2f - height / 2f;
                width = textWidth + 80f;
                height += 240f;
            }
            GUI.matrix *= Matrix4x4.Translate(new Vector2((int)x, (int)y));
            Vector2 mouse = Event.current.mousePosition;
            float ticks = clock.Next();
            StardewUiAtlas.DrawGameMenuFrame(new Rect(0f, 64f, width, height - 64f));
            GameText.DrawAt(new Vector2(40f, 116f), text, face, shadow: GameText.Shadow.None);
            ok.Bounds.position = new Vector2(width - (IsNumber ? 184f : 188f), height - 115f);
            cancel.Bounds.position = new Vector2(width - 120f, height - 115f);
            // Both grow 0.02 a tick, at most 0.2.
            ok.Hover(mouse, ticks / 2f, IsNumber && price != -1 && Value <= least ? 0f : 0.2f);
            cancel.Hover(mouse, ticks / 2f, 0.2f);
            ok.Draw();
            cancel.Draw();
            if (IsNumber) DrawNumber(mouse, ticks, 40f + (int)height / 2);
            if (Time.frameCount == openedFrame) return;
            if (ok.Clicked()) Accept();
            else if (cancel.Clicked()) Cancel();
        }
        finally { HudCanvas.End(previous); }
    }

    private void DrawNumber(Vector2 mouse, float ticks, float y)
    {
        left.Bounds.y = right.Bounds.y = y;
        if (left.Clicked()) Step(-1);
        if (right.Clicked()) Step(1);
        left.Hover(mouse, ticks / 2f, 0.2f);
        right.Hover(mouse, ticks / 2f, 0.2f);
        left.Draw();
        right.Draw();
        if (price != -1)
            GameText.DrawAt(new Vector2(right.Bounds.xMax + 32f, y), $"{(long)price * Value}g", GameText.Face.Dialogue,
                money != null && (long)price * Value > money() ? Color.red : null, GameText.Shadow.None);
        if (box == null) box = Resources.Load<Texture2D>("Startup/TextBox");
        StardewUiAtlas.DrawSheet(box, new Rect(96f, y, 192f, 48f), new Rect(0, 0, 192, 48));
        GameText.DrawAt(new Vector2(112f, y + 12f), typed, GameText.Face.Small);
        if (Event.current.type == EventType.Repaint && Time.unscaledTime % 1f >= 0.5f)
        {
            Color previous = GUI.color;
            GUI.color = GameText.TextColor;
            GUI.DrawTexture(new Rect(114f + GameText.Measure(typed, GameText.Face.Small), y + 8f, 4f, 32f), Texture2D.whiteTexture);
            GUI.color = previous;
        }
        Type();
    }

    /// <summary>TextBox with numbersOnly and as many digits as the highest number has.</summary>
    private void Type()
    {
        Event current = Event.current;
        if (current.type != EventType.KeyDown) return;
        if (current.keyCode == KeyCode.Backspace && typed.Length > 0)
        {
            typed = typed[..^1];
            GameAudio.Play("tinyWhip");
            current.Use();
        }
        else if (current.character is >= '0' and <= '9' && typed.Length < most.ToString().Length)
        {
            typed += current.character;
            GameAudio.Play("cowboy_monsterhit");
            current.Use();
        }
    }
}
