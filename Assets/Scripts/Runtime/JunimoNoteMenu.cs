using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// JunimoNoteMenu and Bundle in HUD pixels: a room's note with its bundles, and the page of one bundle, where items
/// from the bag are laid in the slots by hand (Shift and click does it at once), a part of what is asked at a time. From
/// the game menu the notes can only be read, with arrows between the rooms. The server keeps what is laid down
/// (CommunityBundles.cs) and what is on the cursor.
/// </summary>
public sealed class JunimoNoteMenu : MonoBehaviour
{
    private const float Width = 1280f, Height = 720f;
    private const int AbandonedArea = 6;
    private const float ShakeRate = Mathf.PI / 200f, ShakeForce = 3f * Mathf.PI / 128f, ShakeDecay = 0.0007669904f;

    private static readonly Vector2[] BundleSpots =
    {
        new(592, 136), new(392, 384), new(784, 388), new(304, 252), new(892, 252),
        new(588, 276), new(588, 380), new(440, 164), new(776, 164)
    };

    private static readonly string[] AreaRewards =
    {
        "Phần thưởng: Nhà kính", "Phần thưởng: Sửa cây cầu", "Phần thưởng: Tảng đá lấp lánh bị dời đi",
        "Phần thưởng: Sửa xe goòng", "Phần thưởng: Sửa xe buýt", "Phần thưởng: Tình bạn"
    };

    // Shown in the Junimos' signs only, which have no Vietnamese letters (getAreaEnglishDisplayNameFromNumber, JunimoNoteMenu.cs.10786).
    private static readonly string[] EnglishAreas =
        { "Pantry", "Crafts Room", "Fish Tank", "Boiler Room", "Vault", "Bulletin Board", "Abandoned Joja Mart" };
    private const string Scrambled = "We, the Junimo, are happy to aid you. In return, we ask for gifts of the valley. " +
        "If you are one with the forest then you will see the true nature of this scroll.";

    /// <summary>Bundle.getColorFromColorIndex.</summary>
    internal static readonly Color[] BundleColors =
    {
        new Color32(0, 255, 0, 255), new Color32(255, 20, 147, 255), new Color32(255, 165, 0, 255),
        new Color32(255, 165, 0, 255), new Color32(255, 0, 0, 255), new Color32(173, 216, 230, 255),
        new Color32(0, 255, 255, 255)
    };

    internal static Color BundleColor(int color) => BundleColors[color >= 0 && color < BundleColors.Length ? color : 0];

    private static JunimoNoteMenu instance;
    private static Texture2D shadow;

    /// <summary>Bundle's own sprite: its shake, its frames under the mouse and the flower it opens into.</summary>
    private sealed class Icon
    {
        internal float Rotation, MaxShake, HoverMs = -1f, OpeningMs = -1f;
        internal bool ShakesLeft, Open;
    }

    private readonly BagCursor bag = new();
    private readonly MenuTicks clock = new();
    private readonly RightHold hold = new();
    private readonly float[] scales = new float[InventoryModel.MaxCapacity];
    private readonly List<HudSprite> sprites = new();
    private readonly Dictionary<int, Icon> icons = new();
    private readonly MenuComponent close = MenuComponent.CloseButton(0f, 0f, Width);
    private readonly MenuComponent next = new(new Rect(Width - 128f, 0f, 48f, 44f), new Rect(365, 495, 12, 11));
    private readonly MenuComponent previous = new(new Rect(64f, 0f, 48f, 44f), new Rect(352, 495, 12, 11));
    private readonly MenuComponent back = new(new Rect(88f, 84f, 64f, 64f), new Rect(0, 256, 64, 64), 1f);
    private readonly MenuComponent purchase = new(new Rect(800f, 504f, 260f, 72f), new Rect(517, 286, 65, 20));

    private OnlineGameState game;
    private Texture2D note;
    private int area;
    private bool fromGameMenu;
    private int page = -1;
    /// <summary>The page's slots: the ingredient in each, or -1, and when it was laid there.</summary>
    private int[] slots = Array.Empty<int>();
    private float[] laidAt = Array.Empty<float>();
    private int partialSlot = -1, wantedSlot = -1;
    private ScreenSwipe swipe;
    /// <summary>Bundle.completionTimer: the finished page stays 400 ms after the banner is gone.</summary>
    private float completionMs;
    private int openedFrame;

    public static bool IsOpen => instance != null && instance.enabled;

    private OnlineBundleStatus Status => game == null ? null : game.Snapshot?.bundles;
    private OnlineBundleArea Room => Status?.Area(area);
    private OnlineBundle Page => page < 0 ? null : Array.Find(Room?.bundles ?? Array.Empty<OnlineBundle>(), bundle => bundle.index == page);
    private bool Scramble => Status is { canRead: false };
    private bool CanClick => swipe == null && completionMs <= 0f;

    /// <summary>CommunityCenter.checkBundle: the note of one room, opened where it hangs.</summary>
    public static void Open(OnlineGameState owner, int roomArea)
    {
        if (owner?.Snapshot?.bundles?.Area(roomArea) == null) return;
        Show(owner, roomArea, false);
        // seenJunimoNote, and with it the Wizard's letter of tomorrow; or hasSeenAbandonedJunimoNote.
        owner.BundleAction("read", roomArea, -1, null);
    }

    /// <summary>JunimoNoteMenu(fromGameMenu): the first note still to do, or the one in the abandoned JojaMart.</summary>
    public static void Open(OnlineGameState owner)
    {
        var bundles = owner?.Snapshot?.bundles;
        if (bundles?.areas == null || bundles.areas.Length == 0) return;
        int first = Array.Find(bundles.areas, room => room.noteVisible && !room.complete)?.area ?? 1;
        if (bundles.Missing != null && !owner.Snapshot.milestones.HasSeen("ccMovieTheater")) first = AbandonedArea;
        Show(owner, first, true);
    }

    private static void Show(OnlineGameState owner, int roomArea, bool gameMenu)
    {
        if (instance == null)
        {
            var host = new GameObject("JunimoNoteMenu");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<JunimoNoteMenu>();
        }
        instance.game = owner;
        instance.bag.Online = owner;
        if (instance.note == null) instance.note = Resources.Load<Texture2D>("UI/JunimoNote");
        instance.fromGameMenu = gameMenu;
        instance.openedFrame = Time.frameCount;
        instance.SetUp(roomArea);
        instance.enabled = true;
    }

    /// <summary>setUpMenu.</summary>
    private void SetUp(int roomArea)
    {
        area = roomArea;
        page = -1;
        swipe = null;
        completionMs = 0f;
        sprites.Clear();
        icons.Clear();
        int season = (Mathf.Max(1, game.Snapshot.gameDay) - 1) / 28 % 4;
        foreach (var bundle in Room?.bundles ?? Array.Empty<OnlineBundle>())
            icons[bundle.index] = new Icon { Open = bundle.complete, MaxShake = !bundle.complete && IsOfSeason(bundle, season) ? ShakeForce : 0f };
        GameAudio.Play("shwip");
    }

    private static bool IsOfSeason(OnlineBundle bundle, int season) => bundle.season == new[] { "spring", "summer", "fall", "winter" }[season];

    /// <summary>Closed from outside (a night, a warp): emergencyShutDown puts everything back into the bag.</summary>
    internal static void Shut()
    {
        if (!IsOpen) return;
        instance.bag.Stow();
        if (instance.Status?.Partial != null) instance.game.MoveHeldItem("stow", -1, false, null);
        instance.enabled = false;
    }

    private void Close()
    {
        enabled = false;
        GameAudio.Play("bigDeSelect");
        InputController.SuppressWorldUseAfterModal();
    }

    // ── Input ────────────────────────────────────────────────────────────────────────────────

    private void Update()
    {
        for (int i = sprites.Count - 1; i >= 0; i--)
            if (!sprites[i].Advance(Time.unscaledDeltaTime)) sprites.RemoveAt(i);
        if (Time.frameCount == openedFrame) return;
        Keyboard keyboard = Keyboard.current;
        Gamepad pad = Gamepad.current;
        if (fromGameMenu && page < 0 && !Scramble)
        {
            if (pad?.rightTrigger.wasPressedThisFrame == true) SwapPage(1);
            else if (pad?.leftTrigger.wasPressedThisFrame == true) SwapPage(-1);
        }
        if (page >= 0 && keyboard?.deleteKey.wasPressedThisFrame == true) bag.Discard("trash", "trashcan");
        bool leave = keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || GameKeys.Pressed(GameKey.Interact) || GameKeys.Pressed(GameKey.Menu)) ||
            pad?.buttonEast.wasPressedThisFrame == true;
        if (!leave || completionMs > 0f || bag.IsBusy) return;
        if (page >= 0) ClosePage();
        else if (bag.ReadyToClose) Close();
    }

    /// <summary>closeBundlePage: first what is laid down comes back, then what is held, then the page closes.</summary>
    private void ClosePage()
    {
        if (Status?.Partial != null) Return(false);
        else if (bag.Held != null) bag.Stow();
        else
        {
            TakeDownPage();
            GameAudio.Play("shwip");
        }
    }

    private void TakeDownPage()
    {
        page = -1;
        sprites.Clear();
    }

    /// <summary>ReturnPartialDonations: the first stack to the cursor ("dwop"), the others into the bag ("coin").</summary>
    private void Return(bool toHand) => bag.Send(done =>
    {
        if (Status?.Partial == null) return false;
        GameAudio.Play(toHand && bag.Held == null ? "dwop" : "coin");
        game.BundleAction("return", page, -1, BagCursor.Finish(done), toHand);
        return true;
    });

    private void SwapPage(int direction)
    {
        if (!HasOtherNotes) return;
        // The abandoned mart's own note is none of the six: from it the turn starts at the Pantry or the Bulletin Board.
        int turn = area;
        for (int i = 0; i < 6; i++)
        {
            turn = turn + direction;
            if (turn < 0) turn += 6;
            if (turn >= 6) turn -= 6;
            if (Status.Area(turn) is not { noteVisible: true }) continue;
            SetUp(turn);
            return;
        }
    }

    private bool HasOtherNotes => Array.Exists(Status?.areas ?? Array.Empty<OnlineBundleArea>(), room => room.noteVisible && room.area != area);

    private void HandleMouse(Vector2 mouse)
    {
        Event click = Event.current;
        if (click.type != EventType.MouseDown || click.button > 1 || !CanClick) return;
        bool left = click.button == 0;
        click.Use();
        if (!left)
        {
            if (page < 0) { if (bag.ReadyToClose) Close(); }
            else TakeOne(mouse);
            return;
        }
        if (page < 0)
        {
            if (close.Contains(mouse) && bag.ReadyToClose) Close();
            else if (!Scramble) ClickNote(mouse);
        }
        else ClickPage(mouse);
    }

    private void ClickNote(Vector2 mouse)
    {
        var bundles = Room?.bundles ?? Array.Empty<OnlineBundle>();
        for (int i = 0; i < bundles.Length && i < BundleSpots.Length; i++)
        {
            if (bundles[i].complete || !BundleRect(i).Contains(mouse)) continue;
            OpenPage(bundles[i]);
            GameAudio.Play("shwip");
            return;
        }
        if (HasReward && PresentRect.Contains(mouse) && !fromGameMenu)
        {
            GameAudio.Play("smallSelect");
            enabled = false;
            int room = area;
            OnlineGameState owner = game;
            // The room finished meanwhile is rebuilt as soon as its rewards are closed; otherwise the note opens again.
            owner.OpenBundleRewards(room, () =>
            {
                if (Status?.Area(room) is { complete: false }) Show(owner, room, false);
            });
            return;
        }
        if (!fromGameMenu || !HasOtherNotes) return;
        if (next.Contains(mouse)) SwapPage(1);
        else if (previous.Contains(mouse)) SwapPage(-1);
    }

    private static Rect BundleRect(int place) => new(BundleSpots[place].x, BundleSpots[place].y, 64f, 64f);
    private static readonly Rect PresentRect = new(592f, 512f, 72f, 72f);

    private bool HasReward
    {
        get
        {
            foreach (var _ in PlacedChestUI.Pending(Status, area)) return true;
            return false;
        }
    }

    /// <summary>setUpBundleSpecificPage.</summary>
    private void OpenPage(OnlineBundle bundle)
    {
        sprites.Clear();
        page = bundle.index;
        slots = new int[bundle.gold > 0 ? 0 : Mathf.Max(1, bundle.required)];
        laidAt = new float[slots.Length];
        Array.Fill(slots, -1);
        partialSlot = wantedSlot = -1;
        PlaceItems(bundle, float.NegativeInfinity);
    }

    /// <summary>updateIngredientSlots: each given ingredient in the slot it was laid in, otherwise in the first free one.</summary>
    private void PlaceItems(OnlineBundle bundle, float since)
    {
        for (int i = 0; i < bundle.ingredients.Length && !bundle.complete; i++)
        {
            if (!bundle.ingredients[i].done || Array.IndexOf(slots, i) >= 0) continue;
            int slot = partialSlot >= 0 ? partialSlot : wantedSlot >= 0 && slots[wantedSlot] < 0 ? wantedSlot : Array.IndexOf(slots, -1);
            if (slot < 0) return;
            slots[slot] = i;
            laidAt[slot] = since;
            partialSlot = -1;
        }
        if (Status?.Partial is { } partial && partial.bundle == bundle.index)
        {
            if (partialSlot < 0) partialSlot = wantedSlot >= 0 && slots[wantedSlot] < 0 ? wantedSlot : Array.IndexOf(slots, -1);
        }
        else partialSlot = -1;
    }

    private void ClickPage(Vector2 mouse)
    {
        var bundle = Page;
        if (bundle == null || bundle.complete) return;
        if (close.Contains(mouse) && bag.ReadyToClose) { ClosePage(); return; }
        if (back.Contains(mouse) && bag.ReadyToClose) { ClosePage(); return; }
        int slot = SlotAt(mouse);
        if (slot >= 0)
        {
            var stack = bag.StackAt(slot);
            if (stack != null && !IsLit(stack) && stack.itemId != bag.Held?.itemId) return;
            bool lifts = bag.Held == null;
            bag.ClickSlot(slot);
            if (lifts && BagCursor.ShiftHeld) Donate(partialSlot >= 0 ? partialSlot : Array.IndexOf(slots, -1), quietly: true);
            return;
        }
        var places = Rows(slots.Length, 932f, 540f);
        for (int i = 0; i < places.Count; i++)
        {
            if (!places[i].Contains(mouse)) continue;
            if (bag.Held != null) Donate(i, quietly: false);
            else if (i == partialSlot) Return(!BagCursor.ShiftHeld);
            return;
        }
        if (bundle.gold > 0 && !fromGameMenu && purchase.Contains(mouse)) { Purchase(bundle); return; }
        if (bag.Held != null && !new Rect(0f, 0f, Width, Height).Contains(mouse)) bag.Discard("drop", "throwDownITem");
    }

    /// <summary>tryToDepositThisItem or HandlePartialDonation of what is held, in a free slot or on what lies there already.</summary>
    private void Donate(int slot, bool quietly) => bag.Send(done =>
    {
        var bundle = Page;
        if (bundle == null || slot < 0 || fromGameMenu || slots[slot] >= 0 || partialSlot >= 0 && slot != partialSlot ||
            bag.Held is not { } held || !CanDonate(bundle, held)) return false;
        wantedSlot = slot;
        int given = Given(bundle), target = Status.Partial?.ingredient ?? Array.FindIndex(bundle.ingredients, entry => Fits(held.itemId, entry));
        game.BundleAction("donate", bundle.index, -1, error =>
        {
            if (error != null) HudToast.ShowError(error);
            else Donated(given, slot, target);
            wantedSlot = -1;
            done();
        });
        return true;
    });

    private static int Given(OnlineBundle bundle)
    {
        int given = 0;
        foreach (var entry in bundle.ingredients) if (entry.done) given++;
        return given;
    }

    private void Donated(int givenBefore, int slot, int target)
    {
        if (!IsOpen || Page is not { } bundle) return;
        PlaceItems(bundle, Time.unscaledTime);
        GameAudio.Play(!bundle.complete && Given(bundle) == givenBefore ? "sell" : "newArtifact");
        if (!bundle.complete) return;
        // checkIfBundleIsComplete: the banner, 400 ms more of the page, and the bundle opens into a flower.
        slots[slot] = target;
        laidAt[slot] = Time.unscaledTime;
        swipe = new ScreenSwipe();
        completionMs = 400f;
        CommunityCenterRooms.BundleFinished(area, bundle.color);
    }

    private void Purchase(OnlineBundle bundle)
    {
        if (game.Snapshot.money < bundle.gold) { MoneyDial.Shake(600f); return; }
        bag.Send(done =>
        {
            if (bundle.complete || Page == null) return false;
            game.BundleAction("purchase", bundle.index, -1, BagCursor.Finish(done, () =>
            {
                GameAudio.Play("select");
                CommunityCenterRooms.BundleFinished(area, bundle.color);
                if (IsOpen) FinishBundle(bundle);
            }));
            return true;
        });
    }

    /// <summary>Bundle.completionAnimation.</summary>
    private void FinishBundle(OnlineBundle bundle)
    {
        TakeDownPage();
        int place = Array.FindIndex(Room.bundles, entry => entry.index == bundle.index);
        if (place < 0 || !icons.TryGetValue(bundle.index, out var icon)) return;
        icon.Open = true;
        icon.OpeningMs = 0f;
        GameAudio.Play("dwop");
        Rect around = BundleRect(place);
        Color tint = BundleColor(bundle.color);
        tint.a = 0.5f;
        for (int i = 0; i < 8; i++)
            sprites.Add(HudSprite.Sparkle(new Vector2(UnityEngine.Random.Range((int)around.x - 64, (int)around.xMax + 64),
                UnityEngine.Random.Range((int)around.y - 64, (int)around.yMax + 64)), tint, i * 100f));
    }

    /// <summary>Bundle.shake(1): leaves fall to both sides.</summary>
    private void Rustle(int place, OnlineBundle bundle)
    {
        icons[bundle.index].MaxShake = ShakeForce;
        GameAudio.Play("leafrustle");
        foreach (int side in new[] { -1, 1 })
            sprites.Add(new HudSprite(SheetAnimation.Sheet, new Rect(0f, 50 * 64f + 1f, 64f, 63f), BundleRect(place).position, 1f)
            {
                Frames = 8, FrameMs = 100f, Color = BundleColor(bundle.color), Motion = new Vector2(side, 0.5f),
                Acceleration = new Vector2(0f, 0.02f), Flipped = side > 0, DelayMs = side > 0 ? 50f : 0f
            });
    }

    /// <summary>receiveRightClick on the page: one more of a stack, or one back out of the slot being filled.</summary>
    private void TakeOne(Vector2 mouse)
    {
        if (Page is not { complete: false }) return;
        int slot = SlotAt(mouse);
        if (slot >= 0)
        {
            if (bag.StackAt(slot) is { } stack && IsLit(stack)) bag.TakeFromSlot(slot, BagCursor.ShiftHeld);
            return;
        }
        if (partialSlot < 0 || !Rows(slots.Length, 932f, 540f)[partialSlot].Contains(mouse)) return;
        bag.Send(done =>
        {
            if (Status?.Partial == null || bag.Held is { } held && !Fits(held.itemId, Page.ingredients[Status.Partial.ingredient])) return false;
            game.BundleAction("take-one", page, -1, BagCursor.Finish(done, () => GameAudio.Play("dwop")));
            return true;
        });
    }

    // ── What fits ────────────────────────────────────────────────────────────────────────────

    /// <summary>CommunityCenter.couldThisIngredienteBeUsedInABundle: a note that can be found still asks for this item, whatever the amount.</summary>
    internal static bool Wants(OnlineBundleStatus status, string itemId)
    {
        if (status?.areas == null || string.IsNullOrEmpty(itemId)) return false;
        foreach (var room in status.areas)
            if (room is { noteVisible: true } && Asks(room, itemId)) return true;
        return status.Missing is { noteVisible: true } missing && Asks(missing, itemId);
    }

    private static bool Asks(OnlineBundleArea room, string itemId)
    {
        foreach (var bundle in room.bundles ?? Array.Empty<OnlineBundle>())
            if (!bundle.complete && Array.Exists(bundle.ingredients ?? Array.Empty<OnlineBundleIngredient>(), entry => Fits(itemId, entry))) return true;
        return false;
    }

    /// <summary>IsValidItemForThisIngredientDescription.</summary>
    private static bool Fits(string itemId, OnlineBundleIngredient entry)
    {
        if (entry.done || ItemQuality.Of(itemId) < entry.quality) return false;
        string baseId = ItemQuality.BaseId(itemId);
        return baseId == entry.itemId || entry.itemId.StartsWith("object_", StringComparison.Ordinal) && baseId == "fish_" + entry.itemId.Substring(7);
    }

    /// <summary>CanBePartiallyOrFullyDonated: with the bag and what is laid down, the farmer has enough for the ingredient.</summary>
    private bool CanDonate(OnlineBundle bundle, OnlineStack held)
    {
        var partial = Status?.Partial;
        int index = partial != null ? partial.ingredient : Array.FindIndex(bundle.ingredients, entry => Fits(held.itemId, entry));
        if (index < 0 || index >= bundle.ingredients.Length || !Fits(held.itemId, bundle.ingredients[index])) return false;
        int have = held.amount + (partial?.amount ?? 0);
        foreach (var stack in game.Snapshot.inventory ?? Array.Empty<OnlineStack>())
            if (stack != null && Fits(stack.itemId, bundle.ingredients[index])) have += stack.amount;
        return have >= bundle.ingredients[index].amount;
    }

    /// <summary>HighlightObjects: only what fits while a slot is being filled, otherwise Utility.highlightSmallObjects.</summary>
    private bool IsLit(OnlineStack stack)
    {
        if (Status?.Partial is { } partial && Page is { } bundle) return Fits(stack.itemId, bundle.ingredients[partial.ingredient]);
        var item = game.ResolveItem(stack.itemId);
        if (item == null || ItemMenuDrawing.IsTool(item) || ItemMenuDrawing.IsHat(item) || item is MeleeWeaponData or SlingshotData) return false;
        string id = ItemQuality.BaseId(stack.itemId);
        return EquipmentSlots.RingIndex(stack.itemId) == 0 && !Array.Exists(NotObjects, kind => id.StartsWith(kind, StringComparison.Ordinal));
    }

    private static readonly string[] NotObjects = { "big_craftable_", "furniture_", "ring_", "boot_", "hat_", "weapon_", "wallpaper_", "flooring_" };

    // ── Drawing ──────────────────────────────────────────────────────────────────────────────

    private void OnGUI()
    {
        if (Room == null || note == null) { enabled = false; return; }
        Matrix4x4 matrix = HudCanvas.Begin(-60);
        try
        {
            if (GameOptions.Is(GameOptions.MenuBackgrounds)) GameMenuPagesUI.DrawBehind();
            else StardewUiAtlas.DrawFade(0.5f);
            // The money box stays in its corner of the screen.
            if (Page is { gold: > 0 } && !fromGameMenu) StardewUiAtlas.DrawHudMoneyBox(game.Snapshot.money);
            Matrix4x4 screen = GUI.matrix;
            var corner = new Vector2((int)(HudCanvas.Width / 2f) - 640, (int)(HudCanvas.Height / 2f) - 360);
            GUI.matrix = screen * Matrix4x4.Translate(corner);
            DrawMenu(Event.current.mousePosition, corner.y);
            GUI.matrix = screen;
            swipe?.Draw();
        }
        finally { HudCanvas.End(matrix); }
    }

    private void DrawMenu(Vector2 mouse, float top)
    {
        float ticks = clock.Next();
        if (Event.current.type != EventType.Repaint) { HandleMouse(mouse); return; }
        Advance(ticks);
        if (page >= 0 && hold.Repeats(ticks) && !bag.IsBusy && CanClick) TakeOne(mouse);

        string hover = null;
        ItemData hovered = null;
        if (Page is { } bundle) DrawPage(bundle, mouse, ticks, ref hover, ref hovered);
        else if (DrawNotePage(mouse, ticks, ref hover)) { DrawClose(mouse, ticks); return; }
        SpriteText.DrawScrollCentered(area < AreaRewards.Length ? AreaRewards[area] : "???", Width / 2f, Mathf.Min(Height + 20f, HudCanvas.Height - top - 72f));
        DrawClose(mouse, ticks);
        bag.DrawHeld(mouse);
        Vector2 corner = BagCursor.ScreenCorner();
        if (hovered != null) ItemTooltip.Draw(hovered, corner.x, corner.y);
        else GameText.DrawHoverText(hover, GameText.Face.Dialogue, corner.x, corner.y);
    }

    private void DrawClose(Vector2 mouse, float ticks)
    {
        close.Hover(mouse, ticks, 0.5f);
        close.Draw();
    }

    /// <summary>update: the banner, the finished page's last moment, and every bundle's shake.</summary>
    private void Advance(float ticks)
    {
        float ms = ticks * 1000f / 60f;
        if (swipe != null) { if (swipe.Advance(ms)) swipe = null; }
        else if (completionMs > 0f && (completionMs -= ms) <= 0f && Page is { } finished) FinishBundle(finished);
        else if (completionMs <= 0f && Page is { complete: true } && bag.ReadyToClose) TakeDownPage();

        int season = (Mathf.Max(1, game.Snapshot.gameDay) - 1) / 28 % 4;
        var bundles = Room.bundles;
        for (int i = 0; i < bundles.Length; i++)
        {
            if (!icons.TryGetValue(bundles[i].index, out var icon)) continue;
            if (icon.OpeningMs >= 0f && (icon.OpeningMs += ms) >= 750f)
            {
                icon.OpeningMs = -1f;
                Rustle(i, bundles[i]);
            }
            for (float step = ticks; step > 0f; step -= 1f)
            {
                float part = Mathf.Min(1f, step);
                if (UnityEngine.Random.value < 0.005f * part && (icon.Open || IsOfSeason(bundles[i], season))) icon.MaxShake = ShakeForce;
                if (icon.MaxShake <= 0f) break;
                icon.Rotation += (icon.ShakesLeft ? -ShakeRate : ShakeRate) * part;
                if (icon.ShakesLeft ? icon.Rotation <= -icon.MaxShake : icon.Rotation >= icon.MaxShake) icon.ShakesLeft = !icon.ShakesLeft;
                icon.MaxShake = Mathf.Max(0f, icon.MaxShake - ShakeDecay * part);
            }
        }
    }

    /// <summary>The note itself. True when the farmer cannot read it: nothing else is on it then.</summary>
    private bool DrawNotePage(Vector2 mouse, float ticks, ref string hover)
    {
        DrawPiece(new Rect(0f, 0f, Width, Height), new Rect(0, 0, 320, 180));
        if (Scramble)
        {
            string name = EnglishAreas[area];
            SpriteText.DrawJunimo(name, Width / 2f + 16f - (int)SpriteText.Width(name) / 2, 12f, 9999f, 0.88f);
            SpriteText.DrawJunimo(Scrambled, 96f, 96f, Width - 192f, 0.88f);
            return true;
        }
        SpriteText.DrawCentered(Room.name, Width / 2f + 16f, 12f, new Color(1f, 1f, 1f, 0.88f));
        bool present = HasReward;
        if (present && PresentRect.Contains(mouse)) hover = "Phần thưởng";
        for (int i = 0; i < Room.bundles.Length && i < BundleSpots.Length; i++)
        {
            var bundle = Room.bundles[i];
            if (!icons.TryGetValue(bundle.index, out var icon)) continue;
            bool over = !icon.Open && BundleRect(i).Contains(mouse);
            icon.HoverMs = over ? Mathf.Max(0f, icon.HoverMs) + ticks * 1000f / 60f : -1f;
            if (over) hover = "Gói " + bundle.name;
            // Three frames of 70 ms there and back under the mouse, fifteen of 50 ms when it opens.
            int step = (int)(icon.HoverMs / 70f);
            int frame = icon.OpeningMs >= 0f ? Mathf.Min(14, (int)(icon.OpeningMs / 50f)) : icon.Open ? 15
                : !over || step == 0 ? 1 : new[] { 0, 1, 2, 1 }[step % 4];
            DrawTurned(BundleRect(i), new Rect(bundle.color * 256 % 512 + frame * 16, 244 + bundle.color * 256 / 512 * 16, 16, 16), icon.Rotation);
        }
        if (present)
            DrawPiece(new Rect(PresentRect.x, PresentRect.y, 72f, 80f), new Rect(548 + (int)(Time.unscaledTime / 0.07f) % 4 * 18, 262, 18, 20));
        foreach (var sprite in sprites) sprite.Draw(Vector2.zero);
        if (!fromGameMenu || !HasOtherNotes) return false;
        next.Hover(mouse, ticks);
        previous.Hover(mouse, ticks);
        next.Draw();
        previous.Draw();
        return false;
    }

    private void DrawPage(OnlineBundle bundle, Vector2 mouse, float ticks, ref string hover, ref ItemData hovered)
    {
        DrawPiece(new Rect(0f, 0f, Width, Height), new Rect(320, 0, 320, 180));
        DrawPiece(new Rect(872f, 88f, 128f, 128f), new Rect(bundle.index * 32 % 640, 180 + 32 * (bundle.index * 32 / 640), 32, 32));

        string label = "Gói " + bundle.name;
        float width = GameText.Measure(label, GameText.Face.Dialogue), start = 936f - (int)width / 2;
        DrawPiece(new Rect(start - 16f, 228f, 16f, 68f), new Rect(517, 266, 4, 17));
        DrawPiece(new Rect(start, 228f, (int)width, 68f), new Rect(520, 266, 1, 17));
        DrawPiece(new Rect(936f + (int)width / 2, 228f, 16f, 68f), new Rect(524, 266, 4, 17));
        GameText.DrawAt(new Vector2(936f - width / 2f, 236f), label, GameText.Face.Dialogue,
            new Color(GameText.TextColor.r, GameText.TextColor.g, GameText.TextColor.b, 0.9f), GameText.Shadow.Hover);

        back.Hover(mouse, ticks);
        back.Draw();
        if (bundle.gold > 0)
        {
            if (!fromGameMenu)
            {
                purchase.Hover(mouse, ticks);
                DrawPurchase();
            }
        }
        else DrawIngredients(bundle, mouse, ref hover);
        hovered = DrawBag(bundle, mouse, ticks);
    }

    /// <summary>The purchase button: its picture without the English word on it.</summary>
    private void DrawPurchase()
    {
        float zoom = purchase.Scale;
        var at = new Rect(purchase.Bounds.x + 32f * (4f - zoom), purchase.Bounds.y + 10f * (4f - zoom), 65f * zoom, 20f * zoom);
        DrawPiece(new Rect(at.x, at.y, 3f * zoom, at.height), new Rect(517, 286, 3, 20));
        DrawPiece(new Rect(at.x + 3f * zoom, at.y, at.width - 6f * zoom, at.height), new Rect(519, 286, 1, 20));
        DrawPiece(new Rect(at.xMax - 3f * zoom, at.y, 3f * zoom, at.height), new Rect(579, 286, 3, 20));
        SpriteText.DrawCentered("MUA", at.center.x + 4f, at.y + 2f * zoom + 4f);
    }

    private void DrawIngredients(OnlineBundle bundle, Vector2 mouse, ref string hover)
    {
        var partial = Status.Partial;
        if (partial != null && partial.bundle != bundle.index) partial = null;
        bool offers = partial == null || partialSlot >= 0;
        offers &= !fromGameMenu && bag.Held is { } held && CanDonate(bundle, held);
        var places = Rows(slots.Length, 932f, 540f);
        for (int i = 0; i < places.Count; i++)
        {
            Rect place = places[i];
            bool filling = i == partialSlot && partial != null, given = slots[i] >= 0;
            float alpha = partial != null && !filling ? 0.25f : 1f;
            if (given)
            {
                // ingredientDepositAnimation: six frames of 50 ms, the last stays under the item.
                float age = Time.unscaledTime - laidAt[i];
                int frame = Mathf.Clamp((int)(age / 0.05f), 0, 5);
                if (age >= 0.3f && !float.IsInfinity(laidAt[i]))
                {
                    laidAt[i] = float.NegativeInfinity;
                    GameAudio.Play("cowboy_monsterhit");
                }
                DrawPiece(place, new Rect(530 + frame * 18, 244, 18, 18), new Color(1f, 1f, 1f, alpha));
                DrawIngredient(bundle.ingredients[slots[i]], place.position + new Vector2(4f, 4f), bundle.ingredients[slots[i]].amount, alpha);
                continue;
            }
            bool lit = offers && place.Contains(mouse) && (partial == null || filling);
            Color tint = fromGameMenu ? new Color(211f / 255f, 211f / 255f, 211f / 255f, 0.5f) : Color.white;
            tint.a *= alpha;
            DrawPiece(place, lit ? new Rect(530, 262, 18, 18) : new Rect(512, 244, 18, 18), tint);
            if (filling) DrawIngredient(bundle.ingredients[partial.ingredient], place.position + new Vector2(4f, 4f), partial.amount, alpha);
        }

        var list = Rows(bundle.ingredients.Length, 932f, 364f);
        if (shadow == null) shadow = Resources.Load<NpcCatalog>("NpcCatalog")?.shadowTexture;
        for (int i = 0; i < list.Count; i++)
        {
            var entry = bundle.ingredients[i];
            float alpha = partial != null && partial.ingredient != i ? 0.25f : 1f;
            if (!entry.done && shadow != null)
                StardewUiAtlas.DrawSheet(shadow, new Rect(list[i].center.x - shadow.width * 2f - 4f, list[i].center.y + 4f, shadow.width * 4f, shadow.height * 4f),
                    new Rect(0f, 0f, shadow.width, shadow.height), new Color(1f, 1f, 1f, alpha));
            DrawIngredient(entry, list[i].position, entry.amount, entry.done ? 0.25f : alpha);
            if (list[i].Contains(mouse)) hover = game.ResolveItem(entry.itemId)?.displayName ?? entry.itemId;
        }
    }

    private void DrawIngredient(OnlineBundleIngredient entry, Vector2 at, int amount, float alpha)
    {
        var item = game.ResolveItem(entry.quality > 0 ? entry.itemId + "@" + entry.quality : entry.itemId);
        ItemMenuDrawing.Draw(at, item, amount, 1f, alpha, shadow: false);
    }

    /// <summary>InventoryMenu of six rows, 8 px apart, without tiles.</summary>
    private ItemData DrawBag(OnlineBundle bundle, Vector2 mouse, float ticks)
    {
        ItemData hovered = null;
        for (int i = 0; i < game.Snapshot.bagSize && i < scales.Length; i++)
        {
            Rect cell = SlotRect(i);
            var stack = bag.StackAt(i);
            bool lit = stack != null && IsLit(stack), over = cell.Contains(mouse);
            scales[i] = over && lit ? Mathf.Min(Mathf.Max(1f, scales[i]) + 0.025f * ticks, 1.1f) : Mathf.Max(1f, scales[i] - 0.025f * ticks);
            if (stack == null || game.ResolveItem(stack.itemId) is not ItemData item) continue;
            ItemMenuDrawing.Draw(cell.position, item, stack.amount, scales[i], lit ? 1f : 0.25f, shadow: lit);
            if (over && lit && bag.Held == null && !bundle.complete) hovered = item;
        }
        return hovered;
    }

    private static Rect SlotRect(int slot) => new(128f + slot % 6 * 72f, 140f + slot / 6 * 72f, 64f, 64f);

    private int SlotAt(Vector2 mouse)
    {
        for (int i = 0; i < game.Snapshot.bagSize; i++) if (SlotRect(i).Contains(mouse)) return i;
        return -1;
    }

    /// <summary>addRectangleRowsToList: up to four boxes in a row, more in two, the longer one above.</summary>
    private static List<Rect> Rows(int count, float centerX, float centerY)
    {
        var result = new List<Rect>();
        if (count <= 4) AddRow(result, count, centerX, centerY);
        else
        {
            AddRow(result, (count + 1) / 2, centerX, centerY - 36f);
            AddRow(result, count / 2, centerX, centerY + 40f);
        }
        return result;
    }

    private static void AddRow(List<Rect> list, int boxes, float centerX, float centerY)
    {
        float x = centerX - boxes * 84 / 2;
        for (int i = 0; i < boxes; i++) list.Add(new Rect(x + i * 84f, centerY - 36f, 72f, 72f));
    }

    private void DrawPiece(Rect at, Rect source, Color? tint = null) => StardewUiAtlas.DrawSheet(note, at, source, tint);

    private void DrawTurned(Rect at, Rect source, float radians)
    {
        Matrix4x4 matrix = GUI.matrix;
        GUI.matrix = matrix * Matrix4x4.TRS(at.center, Quaternion.Euler(0f, 0f, radians * Mathf.Rad2Deg), Vector3.one);
        DrawPiece(new Rect(-at.width / 2f, -at.height / 2f, at.width, at.height), source);
        GUI.matrix = matrix;
    }

    /// <summary>
    /// ScreenSwipe(0): a band of sky runs over the screen with "Bundle Complete!" on it, stays 2.7 seconds (or until a
    /// click) and runs off again. Its two clouds are never seen: their source comes out with a negative width.
    /// </summary>
    private sealed class ScreenSwipe
    {
        private const float Speed = 5f, BandHeight = 284f;
        private static readonly Color Ink = new Color32(0, 255, 230, 255), InkShadow = new Color32(0, 92, 175, 255);
        private const string Message = "Hoàn thành gói!";
        private float x, width = 4f, stayMs = 2700f, balloonY = 32f;
        private readonly float textAt = -SpriteText.Width(Message) / 2f;
        private float messageX = float.NaN, balloonX;

        internal ScreenSwipe() => GameAudio.Play("throw");

        /// <summary>True once it has left the screen.</summary>
        internal bool Advance(float ms)
        {
            float screen = HudCanvas.Width;
            if (float.IsNaN(messageX))
            {
                messageX = screen / 2f + textAt;
                balloonX = screen / 2f + 300f + 192f;
            }
            if (stayMs > 0f && width <= screen)
            {
                width += Speed * ms;
                if (width > screen) GameAudio.Play("newRecord");
            }
            else if (stayMs <= 0f)
            {
                x += Speed * ms;
                messageX = Mathf.Max(messageX, x);
                balloonX = Mathf.Max(balloonX, x);
            }
            if (width > screen && stayMs > 0f)
            {
                if (Mouse.current?.leftButton.isPressed == true) stayMs = 0f;
                stayMs -= ms;
                if (stayMs <= 0f) GameAudio.Play("tinyWhip");
            }
            balloonY -= 0.5f * ms * 60f / 1000f;
            return x > screen;
        }

        internal void Draw()
        {
            if (Event.current.type != EventType.Repaint || float.IsNaN(messageX)) return;
            float middle = HudCanvas.Height / 2f, top = (int)middle - BandHeight / 2f;
            StardewUiAtlas.DrawCursorsSprite(new Rect(x, top, width, BandHeight), new Rect(128, 1296, 1, 71));
            // Everything on the band is uncovered with it.
            GUI.BeginGroup(new Rect(0f, 0f, width, HudCanvas.Height));
            StardewUiAtlas.DrawCursorsSprite(new Rect(balloonX, middle + balloonY, 32f, 52f), new Rect(643, 768, 8, 13));
            SpriteText.DrawInk(Message, messageX - 3f, middle - 28f + 3f, InkShadow);
            SpriteText.DrawInk(Message, messageX, middle - 28f, Ink);
            GUI.EndGroup();
        }
    }
}
