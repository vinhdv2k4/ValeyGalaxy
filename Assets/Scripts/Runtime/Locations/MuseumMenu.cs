using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// MuseumMenu in HUD pixels: the exhibition with the bag below. A piece taken from the bag makes room for the tables
/// (the bag slides down) and shows the free ones in green; put on one it is the museum's. With empty hands a piece
/// already there can be picked up and moved to another free table. The server keeps what is on the cursor and every
/// piece's place.
/// </summary>
internal sealed class MuseumMenu : MonoBehaviour
{
    private const float Width = 880f, Height = 680f;
    private const int FadeMs = 800, KeyFadeMs = 500;
    private static readonly Vector2 BagCorner = new(36f, 312f), MapSize = new(50f, 20f), ViewCorner = new(18f, 2f);
    private static readonly Rect BagBounds = new(36f, 312f, 768f, 208f);
    private static readonly Color LightGreen = new Color32(144, 238, 144, 255), MediumSpringGreen = new Color32(0, 250, 154, 255);

    /// <summary>MuseumMenu.state: fading out of the museum, open, fading back, and the museum again.</summary>
    private enum State { Leaving, Open, Returning, Back }

    private static MuseumMenu instance;

    private readonly BagCursor bag = new();
    private readonly MenuTicks clock = new();
    private readonly MenuComponent ok = new(new Rect(884f, 448f, 64f, 64f), new Rect(128, 256, 64, 64), 1f);
    private MuseumDisplay display;
    private Transform view;
    private bool donating, movingDown, fadingToBlack = true;
    private State state;
    private float fadeTimer = FadeMs, offset;
    private int heldPiece = -1;
    private SparklingText sparkle;
    private Vector2 sparkleTile;

    internal static bool IsOpen => instance != null;

    /// <param name="donating">False over highlightNoItems: nothing in the bag can be taken.</param>
    internal static void Open(OnlineGameState online, bool donating)
    {
        var display = MuseumDisplay.Here();
        if (instance != null || display == null || online == null) return;
        instance = new GameObject("Museum menu").AddComponent<MuseumMenu>();
        instance.bag.Online = online;
        instance.display = display;
        instance.donating = donating;
        InputController.SuppressWorldUseAfterModal();
    }

    /// <summary>Closed from outside (night, a warp): what is held goes back, as cleanupBeforeExit.</summary>
    internal static void Close()
    {
        if (instance == null) return;
        instance.bag.Stow();
        Destroy(instance.gameObject);
        instance = null;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (display != null) display.Lifted = -1;
        ReleaseView();
        InputController.SuppressWorldUseAfterModal();
    }

    private void ReleaseView()
    {
        if (view == null) return;
        LocationManager.Instance?.SetCutsceneCameraTarget(null);
        LocationManager.Instance?.SnapCutsceneCamera();
        Destroy(view.gameObject);
        view = null;
    }

    private bool ReadyToClose => heldPiece < 0 && bag.ReadyToClose && !movingDown;

    /// <summary>ReturnToDonatableItems.</summary>
    private void ShowBag()
    {
        movingDown = false;
        heldPiece = -1;
        display.Lifted = -1;
    }

    // ── Input ────────────────────────────────────────────────────────────────────────────────

    private void Update()
    {
        if (display == null || LocationManager.Instance?.CurrentLocation != display.Map) { Close(); return; }
        Keyboard keyboard = Keyboard.current;
        Fade();
        if (instance != this) return;
        if (view != null) FarmPan.Step(view, display.Map, 64f, 4f, MapSize, fadeTimer <= 0f);
        if (fadeTimer > 0f || keyboard == null || !keyboard.escapeKey.wasPressedThisFrame && !GameKeys.Pressed(GameKey.Interact) &&
            !GameKeys.Pressed(GameKey.Menu)) return;
        if (ReadyToClose) Return(KeyFadeMs);
        else if (heldPiece < 0 && movingDown)
        {
            if (bag.Held != null)
            {
                GameAudio.Play("bigDeSelect");
                bag.Stow();
            }
            ShowBag();
        }
    }

    private void Return(int ms)
    {
        state = State.Returning;
        fadeTimer = ms;
        fadingToBlack = true;
    }

    private void Fade()
    {
        if (fadeTimer <= 0f) return;
        fadeTimer -= Time.unscaledDeltaTime * 1000f;
        if (fadeTimer > 0f) return;
        switch (state)
        {
            case State.Leaving:
                state = State.Open;
                view = new GameObject("Museum view").transform;
                view.SetParent(display.Map.transform, false);
                FarmPan.Start(view, display.Map, ViewCorner, MapSize);
                LocationManager.Instance.SetCutsceneCameraTarget(view);
                LocationManager.Instance.SnapCutsceneCamera();
                fadeTimer = FadeMs;
                fadingToBlack = false;
                break;
            case State.Returning:
                ReleaseView();
                state = State.Back;
                fadeTimer = FadeMs;
                fadingToBlack = false;
                break;
            case State.Back:
                Close();
                break;
        }
    }

    private bool CanDonate(OnlineStack stack) =>
        donating && stack != null && MuseumPieces.CanDonate(stack.itemId, bag.Snapshot?.museumDonations);

    /// <summary>receiveLeftClick; <paramref name="mouse"/> by the menu's corner.</summary>
    private void LeftClick(Vector2 mouse, float menuTop)
    {
        bool held = heldPiece >= 0 || bag.Held != null;
        int slot = heldPiece >= 0 || bag.Snapshot == null ? -1 : BagCursor.SlotAt(BagCorner, mouse, bag.Snapshot.bagSize);
        if (slot >= 0)
        {
            if (held) bag.ClickSlot(slot);
            else if (CanDonate(bag.StackAt(slot))) Take(slot, false);
        }
        else if (held)
        {
            if (mouse.y + menuTop < HudCanvas.Height - 352f || movingDown) Place(MouseTile());
        }
        else if (!BagBounds.Contains(mouse) && !bag.IsBusy && display.PieceAt(MouseTile()) is int piece && piece >= 0)
        {
            heldPiece = piece;
            display.Lifted = piece;
            movingDown = true;
        }
        if (!ok.Contains(mouse) || !ReadyToClose) return;
        GameAudio.Play("bigDeSelect");
        Return(FadeMs);
    }

    /// <summary>One of the stack comes to the cursor (with Shift and the right button half of it) and the bag makes way.</summary>
    private void Take(int slot, bool half) => bag.Send(done =>
    {
        if (bag.Held != null || !CanDonate(bag.StackAt(slot))) return false;
        bag.Online.MoveHeldItem("take", slot, half, BagCursor.Finish(done, () => movingDown = true));
        return true;
    });

    private void RightClick(Vector2 mouse)
    {
        if (heldPiece >= 0 || bag.Snapshot == null) return;
        int slot = BagCursor.SlotAt(BagCorner, mouse, bag.Snapshot.bagSize);
        if (slot < 0 || !CanDonate(bag.StackAt(slot))) return;
        if (bag.Held != null) { bag.TakeFromSlot(slot, BagCursor.ShiftHeld); return; }
        GameAudio.Play("dwop");
        Take(slot, BagCursor.ShiftHeld);
    }

    /// <summary>What is held on a free table: a donation, or a piece with a new place.</summary>
    private void Place(Vector2Int tile)
    {
        if (!display.IsFree(tile)) return;
        if (heldPiece >= 0)
        {
            int piece = heldPiece;
            bag.Send(done =>
            {
                if (heldPiece != piece) return false;
                bag.Online.ArrangeMuseum(piece, tile.x, tile.y, BagCursor.Finish(done, () =>
                {
                    if (this == null) return;
                    GameAudio.Play("stoneStep");
                    GameAudio.Play("newArtifact");
                    display.Refresh();
                    ShowBag();
                }));
                return true;
            });
            return;
        }
        bag.Send(done =>
        {
            if (!CanDonate(bag.Held)) return false;
            int rewards = bag.Snapshot.museumRewards?.Length ?? 0;
            bool quest = bag.Snapshot.museumQuest?.quest == "quest24";
            bag.Online.DonateToMuseum(bag.Held.itemId, tile.x, tile.y, BagCursor.Finish(done, () =>
            {
                if (this == null) return;
                GameAudio.Play("stoneStep");
                bool earned = (bag.Snapshot.museumRewards?.Length ?? 0) > rewards;
                GameAudio.Play(earned ? "reward" : "newArtifact");
                if (earned)
                {
                    sparkle = new SparklingText("Phần thưởng mới!", MediumSpringGreen, Color.white);
                    sparkleTile = tile;
                }
                // completeQuest(24).
                if (quest) QuestTurnIns.ShowCompletion("Gunther", null, reward: true);
                display.Refresh();
                ShowBag();
            }));
            return true;
        });
    }

    // ── The museum on the screen ─────────────────────────────────────────────────────────────

    private Vector2Int MouseTile()
    {
        Camera camera = Camera.main;
        if (camera == null || Mouse.current == null) return new Vector2Int(-1, -1);
        Vector3 local = display.Map.transform.InverseTransformPoint(camera.ScreenToWorldPoint(Mouse.current.position.ReadValue()));
        return new Vector2Int(Mathf.FloorToInt(local.x), -Mathf.FloorToInt(local.y));
    }

    /// <summary>A place of the map in HUD pixels; <paramref name="tile"/> counts from the map's top left.</summary>
    private Vector2 OnScreen(Vector2 tile)
    {
        Vector3 at = Camera.main.WorldToScreenPoint(display.Map.transform.TransformPoint(new Vector3(tile.x, 1f - tile.y, 0f)));
        return new Vector2(at.x, Screen.height - at.y) / HudCanvas.Scale;
    }

    // ── Drawing ──────────────────────────────────────────────────────────────────────────────

    private void OnGUI()
    {
        if (instance != this || display == null || Camera.main == null) return;
        Matrix4x4 previous = HudCanvas.Begin(-50);
        try
        {
            float ticks = clock.Next();
            // 8 px a tick until it is a third of the menu lower.
            offset = movingDown ? Mathf.Min(232f, offset + 8f * ticks) : Mathf.Max(0f, offset - 8f * ticks);
            if ((fadeTimer <= 0f || !fadingToBlack) && state != State.Back) DrawMenu(ticks);
            // blackFadeAlpha: over 1500 ms, of which only the last 800 (or 500) are seen.
            if (fadeTimer > 0f) StardewUiAtlas.DrawFade(fadingToBlack ? (1500f - fadeTimer) / 1500f : fadeTimer / 1500f);
        }
        finally { HudCanvas.End(previous); }
    }

    private void DrawMenu(float ticks)
    {
        Vector2 screenMouse = Event.current.mousePosition;
        bool repaint = Event.current.type == EventType.Repaint;
        if (repaint && (heldPiece >= 0 || bag.Held != null))
        {
            float size = (OnScreen(Vector2.one) - OnScreen(Vector2.zero)).x;
            foreach (Vector2Int tile in display.Tables)
                if (display.IsFree(tile))
                {
                    Vector2 at = OnScreen(tile);
                    StardewUiAtlas.DrawCursorsSprite(new Rect(at.x, at.y, size, size), new Rect(448, 128, 64, 64), LightGreen);
                }
        }

        Matrix4x4 screen = GUI.matrix;
        float top = HudCanvas.Height - Height + offset;
        GUI.matrix = screen * Matrix4x4.Translate(new Vector2((int)(HudCanvas.Width / 2f - Width / 2f), top));
        Vector2 mouse = Event.current.mousePosition;
        if (!repaint) HandleMouse(mouse, top);
        else if (heldPiece < 0)
        {
            StardewUiAtlas.DrawGameMenuFrame(new Rect(-20f, 264f, Width, 288f));
            ok.Hover(mouse, ticks * 1.25f);
            ok.Draw();
            bag.DrawSlots(BagCorner, mouse, ticks, highlight: CanDonate);
        }
        GUI.matrix = screen;
        if (!repaint) return;

        if (heldPiece >= 0) ItemMenuDrawing.Draw(screenMouse + new Vector2(8f, 8f), bag.Online.ResolveItem("object_" + heldPiece), 1, 1f);
        else bag.DrawHeld(screenMouse - new Vector2(8f, 8f));
        if (sparkle == null) return;
        Vector2 middle = OnScreen(new Vector2(sparkleTile.x + 0.5f, sparkleTile.y - 0.75f));
        sparkle.Draw(new Vector2(middle.x - sparkle.Width / 2f, middle.y));
        if (!sparkle.Advance(ticks)) sparkle = null;
    }

    private void HandleMouse(Vector2 mouse, float top)
    {
        Event click = Event.current;
        if (click.type != EventType.MouseDown || click.button > 1) return;
        bool left = click.button == 0;
        click.Use();
        if (fadeTimer > 0f) return;
        if (left) LeftClick(mouse, top);
        else RightClick(mouse);
    }
}

/// <summary>SparklingText in HUD pixels: letters on a wave that dies down, with sparkles about them, fading in the last half second.</summary>
internal sealed class SparklingText
{
    private readonly string text;
    private readonly Color color, sparkleColor;
    private readonly List<HudSprite> sparkles = new();
    private float left, decay = 1f, pendingTicks;
    private int amplitude;

    internal SparklingText(string text, Color color, Color sparkleColor, float durationMs = 2500f, int amplitude = 64)
    {
        left = durationMs;
        this.amplitude = amplitude;
        this.text = text;
        this.color = color;
        this.sparkleColor = sparkleColor;
        Width = GameText.Measure(text, GameText.Face.Dialogue);
    }

    internal float Width { get; }

    /// <summary>False once it is over.</summary>
    internal bool Advance(float ticks)
    {
        pendingTicks += ticks;
        for (; pendingTicks >= 1f; pendingTicks--)
        {
            left -= 1000f / 60f;
            decay -= 0.001f;
            amplitude = (int)(amplitude * decay);
            if (left > 500f && UnityEngine.Random.value < 0.1f)
                sparkles.Add(new HudSprite(SheetAnimation.Sheet, new Rect(0f, 704f, 64f, 64f),
                    new Vector2(UnityEngine.Random.Range(-32, (int)Width + 32), UnityEngine.Random.Range(-32, 76)), 1f)
                    { Frames = 6, FrameMs = UnityEngine.Random.Range(100, 600) / 6, Color = sparkleColor });
        }
        sparkles.RemoveAll(sparkle => !sparkle.Advance(ticks / 60f));
        return left > 0f;
    }

    internal void Draw(Vector2 at)
    {
        float alpha = Mathf.Clamp01(left / 500f), x = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            string letter = text[i].ToString();
            Vector2 place = at + new Vector2(x, amplitude / 2 * Mathf.Sin(2f * Mathf.PI / 500f * (left - i * 100f)));
            foreach (Vector2 side in new[] { Vector2.left, Vector2.right, Vector2.down, Vector2.up })
                GameText.DrawAt(place + side * 2f, letter, GameText.Face.Dialogue, Color.black, GameText.Shadow.None);
            GameText.DrawAt(place, letter, GameText.Face.Dialogue, color, GameText.Shadow.None, 1f, alpha);
            x += (int)GameText.Measure(letter, GameText.Face.Dialogue);
        }
        foreach (HudSprite sparkle in sparkles) sparkle.Draw(at);
    }
}
