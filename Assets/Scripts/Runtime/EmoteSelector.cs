using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Menus/EmoteSelector: every emote in three columns, to put one on a place of the emote menu; the ring at the left shows
/// which place. Laid out in the original's pixels, from the menu's corner.
/// </summary>
internal sealed class EmoteSelector : MonoBehaviour
{
    private const float Width = 880f, Height = 744f, RowHeight = 68f;
    // scrollView: (64, borderWidth + spaceToClearTopBorder - 4), 128 px narrower.
    private static readonly Rect View = new(64f, 132f, Width - 128f, Height - 192f);
    private static float ColumnWidth => (int)(View.width / 3f);

    private static EmoteSelector instance;
    private readonly MenuTicks clock = new();
    private readonly MenuComponent ok = new(new Rect(Width - 40f - 16f - 64f, Height - 40f - 96f + 16f, 64f, 64f), new Rect(128, 256, 64, 64), 1f, shadow: true);
    private readonly MenuComponent[] buttons = new MenuComponent[FarmerEmote.All.Length];
    private OnlineGameState online;
    private FarmerEmotes farmer;
    private int place, chosen, hovered, openedFrame;
    private bool busy;

    internal static bool IsOpen => instance != null && instance.enabled;

    internal static void Open(OnlineGameState online, FarmerEmotes farmer, int place)
    {
        if (online?.Snapshot?.emoteFavorites == null || farmer == null) return;
        if (instance == null)
        {
            var host = new GameObject("EmoteSelector");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<EmoteSelector>();
        }
        GameAudio.Play("shwip");
        farmer.End();
        farmer.GetComponent<CharacterMotor>().FaceTowards(Vector2.down);
        instance.online = online;
        instance.farmer = farmer;
        instance.place = place;
        instance.chosen = FarmerEmote.IndexOf(online.Snapshot.emoteFavorites[place]);
        instance.hovered = -1;
        instance.busy = false;
        instance.LayOut();
        instance.openedFrame = Time.frameCount;
        instance.enabled = true;
        InputController.SuppressWorldUseAfterModal();
    }

    internal static void Close() => Close("bigDeSelect");

    private static void Close(string sound)
    {
        if (!IsOpen) return;
        instance.enabled = false;
        if (sound != null) GameAudio.Play(sound);
        if (instance.farmer != null) instance.farmer.HoldStill();
        InputController.SuppressWorldUseAfterModal();
    }

    /// <summary>RepositionScrollElements: down the first column, then the next.</summary>
    private void LayOut()
    {
        float x = View.x + 8f, y = 4f;
        for (int i = 0; i < buttons.Length; i++)
        {
            if (View.y + y + RowHeight > View.yMax) (x, y) = (x + ColumnWidth, 4f);
            buttons[i] = new MenuComponent(new Rect(x, View.y + y, 80f, RowHeight), EmoteMenu.SourceOf(i), 4f, EmoteMenu.Sheet, true);
            y += RowHeight;
        }
    }

    private void Update()
    {
        if (farmer == null || online == null || online.Snapshot == null) { enabled = false; return; }
        if (Time.frameCount != openedFrame && (Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
            GameKeys.Pressed(GameKey.Menu) || GameKeys.Pressed(GameKey.Interact) || Gamepad.current?.buttonEast.wasPressedThisFrame == true)) Close();
    }

    private void OnGUI()
    {
        if (farmer == null) return;
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            GUI.matrix *= Matrix4x4.Translate(new Vector2((int)(HudCanvas.Width / 2f - Width / 2f), Mathf.Max(0f, (int)(HudCanvas.Height / 2f - 340f - 64f))));
            Vector2 mouse = Event.current.mousePosition;
            int over = Array.FindIndex(buttons, button => new Rect(button.Bounds.x, button.Bounds.y, ColumnWidth, RowHeight).Contains(mouse));
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                Event.current.Use();
                if (over >= 0) Pick(over);
                else if (ok.Contains(mouse)) Close();
            }
            else if (Event.current.type == EventType.Repaint) Draw(mouse, over);
        }
        finally { HudCanvas.End(previous); }
    }

    private void Draw(Vector2 mouse, int over)
    {
        float ticks = clock.Next();
        StardewUiAtlas.DrawTextureBox(new Rect(-136f, 120f, 192f, 164f), StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect,
            Color.white, 1f, false);
        // Game1.drawDialogueBox: the frame begins 64 px under the menu's top.
        StardewUiAtlas.DrawGameMenuFrame(new Rect(0f, 64f, Width, Height - 64f));
        int light = over == chosen ? -1 : over;
        if (light != hovered && light >= 0) GameAudio.Play("shiny4");
        hovered = light;
        bool second = Time.unscaledTime % 0.5f < 0.25f;
        for (int i = 0; i < buttons.Length; i++)
        {
            MenuComponent button = buttons[i];
            button.Hover(i == over ? button.Bounds.center : new Vector2(-1f, -1f), ticks);
            var tint = new Color(1f, 1f, 1f, i == chosen ? 0.4f : 1f);
            // The animated ones show their other picture for the first half of every half second.
            button.Source = EmoteMenu.SourceOf(i);
            if (i != chosen && second && FarmerEmote.All[i].Frames != null) button.Source.x += 80f;
            button.Draw(tint);
            GameText.DrawAt(new Vector2(button.Bounds.xMax, button.Bounds.y + 34f - GameText.LineHeight(GameText.Face.Small) / 2f),
                FarmerEmote.All[i].Name, GameText.Face.Small);
        }
        for (int i = 0; i < 8; i++)
        {
            float angle = 2f * Mathf.PI * i / 8f;
            var at = new Vector2((int)(-64f + (int)(Mathf.Cos(angle) * 12f) * 4 - 3.5f), (int)(192f + (int)(-Mathf.Sin(angle) * 12f) * 4 - 3.5f));
            var source = new Rect(64 + (i == place ? 8 : 0), 48, 8, 8);
            // Utility.drawWithShadow without a scale of its own draws at 4.
            StardewUiAtlas.DrawSheet(EmoteMenu.Sheet, new Rect(at.x - 4f, at.y + 4f, 32f, 32f), source, new Color(0f, 0f, 0f, 0.35f));
            StardewUiAtlas.DrawSheet(EmoteMenu.Sheet, new Rect(at, new Vector2(32f, 32f)), source);
        }
        ok.Hover(mouse, ticks);
        ok.Draw();
    }

    private void Pick(int emote)
    {
        if (busy) return;
        busy = true;
        OnlineGameState game = online;
        FarmerEmotes who = farmer;
        GameAudio.Play("drumkit6");
        game.SetEmoteFavorite(place, FarmerEmote.All[emote].Id, _ =>
        {
            // A menu closed meanwhile stays closed.
            if (!IsOpen) return;
            Close(null);
            EmoteMenu.Open(game, who);
        });
    }
}
