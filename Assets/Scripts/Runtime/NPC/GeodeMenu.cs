using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// GeodeMenu: Clint's anvil and what to do beside it, over the farmer's bag, in HUD pixels. A geode is carried on the cursor
/// to the anvil; 25g and 2.7 seconds later what was in it lies in the bag. The server decides that when the hammer starts,
/// so the bag hides it until the end.
/// </summary>
internal sealed class GeodeMenu : MonoBehaviour
{
    private const float Width = 880f, Height = 680f;
    private const int Fee = 25;
    /// <summary>Clint's frames 8, 9, 10, 11, 12, 8: the hammer falls with the eleventh. Then eight frames of the stone breaking.</summary>
    private const float HammerFalls = 0.58f, StoneGone = 0.7f, TroveDelay = 0.5f, TroveGone = 0.5f, Length = 2.7f;
    private static readonly (int Frame, float End)[] HammerFrames = { (8, 0.3f), (9, 0.5f), (10, HammerFalls), (11, 0.78f), (12, 0.88f) };
    private static readonly Vector2 BagCorner = new(48f, 444f), Trash = new(884f, 312f);
    private static readonly Rect Anvil = new(36f, 100f, 560f, 308f);
    private static GeodeMenu instance;

    private readonly BagCursor bag = new();
    private readonly MenuTicks clock = new();
    private readonly RightHold hold = new();
    private readonly MenuComponent ok = new(new Rect(884f, 448f, 64f, 64f), new Rect(128, 256, 64, 64), 1f);
    private readonly List<(Vector2 At, Vector2 Motion, float Spin, float Delay, bool Smoke)> fluff = new();
    private Texture2D clint, animations, trovePieces;
    private OnlineGameState game;
    private string cracked;
    private OnlineGeodeReward treasure;
    private float startedAt = -1f, fullUntil, wiggleUntil;
    private bool hammered, shown;
    private int openedFrame;

    internal static bool IsOpen => instance != null && instance.enabled;
    private bool IsCracking => startedAt >= 0f;
    private bool ReadyToClose => bag.ReadyToClose && !IsCracking;

    internal static bool IsGeode(string itemId) =>
        itemId is "object_535" or "object_536" or "object_537" or "object_749" or "object_275";

    internal static void Open(OnlineGameState online)
    {
        if (online == null || online.Snapshot == null) return;
        if (instance == null)
        {
            var host = new GameObject("GeodeMenu");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<GeodeMenu>();
            var catalog = Resources.Load<NpcCatalog>("NpcCatalog");
            var frames = catalog != null ? catalog.characters.Find(character => character.name == "Clint")?.animationFrames : null;
            instance.clint = frames is { Length: > 0 } && frames[0] != null ? frames[0].texture : null;
            instance.animations = catalog != null ? catalog.animationsAtlas : null;
            var doors = Resources.Load<MapDoorCatalog>("MapDoorCatalog");
            instance.trovePieces = doors != null ? doors.SceneSheet("temporary_sprites_1") : null;
        }
        instance.game = instance.bag.Online = online;
        instance.startedAt = -1f;
        instance.fullUntil = instance.wiggleUntil = 0f;
        instance.bag.HiddenItem = null;
        instance.openedFrame = Time.frameCount;
        instance.enabled = true;
        InputController.SuppressWorldUseAfterModal();
    }

    /// <summary>emergencyShutDown: what is held goes back into the bag.</summary>
    internal static void Close()
    {
        if (!IsOpen) return;
        instance.bag.Stow();
        instance.Leave();
    }

    private void Leave()
    {
        startedAt = -1f;
        bag.HiddenItem = null;
        enabled = false;
        InputController.SuppressWorldUseAfterModal();
    }

    private void Update()
    {
        if (game == null) { Leave(); return; }
        if (IsCracking) UpdateCracking();
        if (Time.frameCount == openedFrame || !ReadyToClose) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard?.escapeKey.wasPressedThisFrame != true && !GameKeys.Pressed(GameKey.Interact) &&
            Gamepad.current?.buttonEast.wasPressedThisFrame != true) return;
        GameAudio.Play("bigDeSelect");
        Leave();
    }

    // ── The anvil ────────────────────────────────────────────────────────────────────────────

    /// <summary>receiveLeftClick on the anvil with a geode, 25g and a free place in the bag for what comes out.</summary>
    private void ClickAnvil() => bag.Send(done =>
    {
        if (IsCracking) return false;
        if (game.Snapshot.money < Fee)
        {
            wiggleUntil = Time.unscaledTime + 0.5f;
            MoneyDial.Shake();
            return false;
        }
        if (bag.Held is not { } held || !IsGeode(held.itemId)) return false;
        int free = 0;
        for (int slot = 0; slot < game.Snapshot.bagSize; slot++) if (bag.StackAt(slot) == null) free++;
        if (free == 0 || free == 1 && held.amount > 1)
        {
            wiggleUntil = Time.unscaledTime + 0.5f;
            fullUntil = Time.unscaledTime + 1.5f;
            return false;
        }
        string id = held.itemId;
        var before = game.Snapshot.inventory;
        game.CrackGeode(-1, id, (reward, error) =>
        {
            if (error != null) HudToast.ShowError(error);
            else if (IsOpen) StartCracking(id, reward, before);
            done();
        });
        return true;
    });

    private void StartCracking(string geode, OnlineGeodeReward reward, OnlineStack[] before)
    {
        cracked = geode;
        treasure = reward;
        startedAt = Time.unscaledTime;
        hammered = shown = false;
        fluff.Clear();
        GameAudio.Play("stoneStep");
        GameAudio.PlayMusic("none");
        if (reward == null) return;
        // Where it already lies in the bag.
        foreach (var stack in game.Snapshot.inventory)
        {
            if (stack == null || stack.itemId != reward.itemId) continue;
            var old = Array.Find(before ?? Array.Empty<OnlineStack>(), entry => entry != null && entry.slot == stack.slot);
            int added = stack.amount - (old != null && old.itemId == stack.itemId ? old.amount : 0);
            if (added <= 0) continue;
            bag.HiddenItem = (stack.slot, added);
            break;
        }
    }

    private bool IsTrove => cracked == "object_275";

    private void UpdateCracking()
    {
        float elapsed = Time.unscaledTime - startedAt;
        if (!hammered && elapsed >= HammerFalls)
        {
            hammered = true;
            GameAudio.Play("hammer");
            GameAudio.Play(IsTrove ? "woodWhack" : "stoneCrack");
            if (IsTrove) AddFluff();
        }
        if (!shown && elapsed >= HammerFalls + (IsTrove ? TroveDelay + TroveGone : StoneGone))
        {
            shown = true;
            GameAudio.Play(IsPrecious ? "discoverMineral" : "newArtifact");
        }
        if (elapsed < Length) return;
        startedAt = -1f;
        treasure = null;
        bag.HiddenItem = null;
    }

    private bool IsPrecious => treasure != null &&
        (!treasure.itemId.StartsWith("object_", StringComparison.Ordinal) || ItemCatalogInfo.SellPrice(treasure.itemId) > 75);

    /// <summary>The trove's lid: six puffs of its dust and six chips of its wood.</summary>
    private void AddFluff()
    {
        for (int i = 0; i < 6; i++)
        {
            float x = Anvil.x + 360f + UnityEngine.Random.Range(0, 21), y = Anvil.y + 176f;
            fluff.Add((new Vector2(x, y), new Vector2(UnityEngine.Random.Range(-20, 21) / 10f, UnityEngine.Random.Range(5, 20) / 10f),
                UnityEngine.Random.Range(-5, 6) * 180f / 256f, i * 0.02f, true));
            fluff.Add((new Vector2(x, y), new Vector2(UnityEngine.Random.Range(-30, 31) / 10f, UnityEngine.Random.Range(-7, -4)),
                UnityEngine.Random.Range(-5, 6) * 180f / 256f, i * 0.01f, false));
        }
    }

    // ── Drawing ──────────────────────────────────────────────────────────────────────────────

    private void OnGUI()
    {
        if (game == null || game.Snapshot == null) return;
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            StardewUiAtlas.DrawFade(0.4f);
            // MenuWithInventory's place; pushed to the top of a low window it stands 96 px higher again.
            float y = (int)HudCanvas.Height / 2 - (int)(Height / 2f);
            if (y <= 136f) y = 40f;
            GUI.matrix *= Matrix4x4.Translate(new Vector2(Mathf.Max(0, (int)HudCanvas.Width / 2 - (int)(Width / 2f)), y));
            Vector2 mouse = Event.current.mousePosition;
            if (Event.current.type != EventType.Repaint) HandleMouse(mouse);
            else DrawMenu(mouse, clock.Next());
        }
        finally { HudCanvas.End(previous); }
    }

    private void ClickBag(Vector2 mouse, bool left)
    {
        int slot = BagCursor.SlotAt(BagCorner, mouse, game.Snapshot.bagSize);
        if (slot < 0 || bag.IsHidden(slot)) return;
        // highlightGeodes: with an empty hand only geodes can be picked up.
        if (bag.Held == null && !IsGeode(bag.StackAt(slot)?.itemId)) return;
        if (left) bag.ClickSlot(slot);
        else bag.TakeFromSlot(slot, BagCursor.ShiftHeld);
    }

    private void HandleMouse(Vector2 mouse)
    {
        Event click = Event.current;
        if (click.type != EventType.MouseDown || click.button > 1 || Time.frameCount == openedFrame) return;
        bool left = click.button == 0;
        click.Use();
        ClickBag(mouse, left);
        if (!left) return;
        if (ok.Contains(mouse) && ReadyToClose)
        {
            GameAudio.Play("bigDeSelect");
            Leave();
        }
        else if (BagCursor.TrashRect(Trash).Contains(mouse)) bag.Discard("trash", "trashcan");
        else if (Anvil.Contains(mouse)) ClickAnvil();
    }

    private void DrawMenu(Vector2 mouse, float ticks)
    {
        if (hold.Repeats(ticks) && !bag.IsBusy) ClickBag(mouse, false);
        bag.DrawTrash(Trash, mouse, ticks, falls: false);
        StardewUiAtlas.DrawGameMenuFrame(new Rect(0f, 64f, Width, Height - 64f));
        StardewUiAtlas.DrawHorizontalPartition(392f, Width);
        StardewUiAtlas.DrawMenuTile(44, new Rect(576f, 64f, 64f, 64f));
        StardewUiAtlas.DrawMenuTile(63, new Rect(576f, 128f, 64f, 296f));
        StardewUiAtlas.DrawMenuTile(39, new Rect(576f, 392f, 64f, 64f));
        DrawDescription();
        ok.Hover(mouse, ticks * 1.25f);
        ok.Draw();
        ItemData hovered = bag.DrawSlots(BagCorner, mouse, ticks, highlight: stack => bag.Held != null || IsGeode(stack.itemId));
        StardewUiAtlas.DrawHudMoneyBox(game.Snapshot.money);

        StardewUiAtlas.DrawCursorsSprite(new Rect(Anvil.x, Anvil.y, 560f, 312f), new Rect(0, 512, 140, 78), Color.white);
        float elapsed = IsCracking ? Time.unscaledTime - startedAt : 0f;
        if (IsCracking) DrawCracking(elapsed);
        int frame = 8;
        foreach (var step in HammerFrames)
            if (IsCracking && elapsed < step.End) { frame = step.Frame; break; }
        if (clint != null)
            StardewUiAtlas.DrawSheet(clint, new Rect(Anvil.x + 384f, Anvil.y + 64f, 128f, 192f),
                new Rect(frame % (clint.width / 32) * 32, frame / (clint.width / 32) * 48, 32, 48));

        Vector2 corner = BagCursor.ScreenCorner();
        int refund = BagCursor.TrashRect(Trash).Contains(mouse) ? bag.Refund() : 0;
        if (hovered != null) ItemTooltip.Draw(hovered, corner.x, corner.y, bag.Held != null, instead: bag.HoverText);
        else if (refund > 0) GameText.DrawTooltip("Giá thu hồi", null, corner.x, corner.y, null, refund);
        bag.DrawHeld(mouse - new Vector2(8f, 8f));
    }

    /// <summary>MenuWithInventory's description, 224 px wide and never higher than 320; it wiggles when something is refused.</summary>
    private void DrawDescription()
    {
        string text = Time.unscaledTime < fullUntil ? "Túi đồ của bạn đã đầy." // GeodeMenu_InventoryFull
            : game.Snapshot.money < Fee ? "Bạn không có đủ tiền để đập geode." // GeodeMenu_Description_NotEnoughMoney
            : "Đặt một viên geode lên đe để đập nó ra. (25g)"; // GeodeMenu_Description
        const GameText.Face face = GameText.Face.Small;
        float scale = 1f;
        while (scale > 0.5f && GameText.MeasureHeight(text, 224f, face, scale) > 320f) scale -= 0.1f;
        Vector2 at = new(618f, 104f);
        if (Time.unscaledTime < wiggleUntil) at += new Vector2(UnityEngine.Random.Range(-2, 3), UnityEngine.Random.Range(-2, 3));
        Color color = GameText.TextColor;
        color.a = 0.75f;
        GameText.Draw(new Rect(at.x, at.y, 224f, 400f), text, face, color, scale, leftShadow: true);
    }

    private void DrawCracking(float elapsed)
    {
        float since = elapsed - HammerFalls, opening = since - (IsTrove ? TroveDelay : 0f);
        if (since < 0f)
        {
            if (game.ResolveItem(cracked) is ItemData geode)
                ItemMenuDrawing.Draw(Anvil.position + (IsTrove ? new Vector2(352f, 168f) : new Vector2(360f, 160f)), geode, 1, 1f);
            return;
        }
        // The stone's last picture stays until the end.
        if (IsTrove)
            StardewUiAtlas.DrawSheet(trovePieces, new Rect(Anvil.x + 348f, Anvil.y + 160f, 72f, 84f),
                new Rect(388 + 18 * Mathf.Min(5, (int)(since * 10f)), 123, 18, 21));
        else
            StardewUiAtlas.DrawSheet(animations, new Rect(Anvil.x + 360f, Anvil.y + 160f, 64f, 64f),
                new Rect(64 * Mathf.Min(7, (int)(since * 10f)), cracked == "object_536" ? 512 : cracked == "object_537" ? 576 : 448, 64, 64));
        foreach (var (start, motion, spin, delay, smoke) in fluff) DrawFluff(start, motion, spin, (since - delay) * 60f, smoke);
        if (opening < 0f || treasure == null) return;
        // One pixel a tick up, and one more in the first three pictures.
        float up = Mathf.Min(opening, IsTrove ? TroveGone : StoneGone) * 60f;
        up = Mathf.Floor(up) + Mathf.Floor(Mathf.Min(up, 18f));
        if (game.ResolveItem(treasure.itemId) is ItemData item)
            ItemMenuDrawing.Draw(Anvil.position + new Vector2(360f, 160f - up), item, treasure.amount, 1f);
        float sparkle = opening - (IsTrove ? TroveGone : StoneGone);
        if (sparkle >= 0f && sparkle < 0.8f && IsPrecious)
            StardewUiAtlas.DrawSheet(animations, new Rect(Anvil.x + 360f, Anvil.y + 160f - up, 64f, 64f), new Rect(64 * (int)(sparkle * 10f), 640, 64, 64));
    }

    private void DrawFluff(Vector2 start, Vector2 motion, float spin, float ticks, bool smoke)
    {
        float alpha = 1f - (smoke ? 0.02f : 0.015f) * ticks;
        if (ticks < 0f || alpha <= 0f) return;
        float scale = smoke ? 3f + 0.01f * ticks : 4f, size = (smoke ? 10f : 5f) * scale;
        Vector2 middle = start + motion * ticks + (smoke ? Vector2.zero : new Vector2(0f, 0.125f * ticks * ticks)) + new Vector2(size, size) / 2f;
        Matrix4x4 matrix = GUI.matrix;
        GUI.matrix = matrix * Matrix4x4.TRS(middle, Quaternion.Euler(0f, 0f, spin * ticks), Vector3.one);
        var place = new Rect(-size / 2f, -size / 2f, size, size);
        if (smoke) StardewUiAtlas.DrawCursorsSprite(place, new Rect(372, 1956, 10, 10), new Color(1f, 222f / 255f, 198f / 255f, alpha));
        else StardewUiAtlas.DrawSheet(trovePieces, place, new Rect(499, 132, 5, 5), new Color(1f, 1f, 1f, alpha));
        GUI.matrix = matrix;
    }
}
