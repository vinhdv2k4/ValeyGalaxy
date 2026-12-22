using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UIText = UnityEngine.UI.Text;

/// <summary>
/// ItemGrabMenu in HUD pixels: the chest's 36 places over the farmer's bag. A click sends a stack to the other side, a
/// right click one of it (with Shift half); beside it the chest is sorted, filled up and painted. A fishing treasure is the
/// same menu with places that only give, and so are the rewards of the Junimos' bundles and of the museum.
/// </summary>
public sealed class PlacedChestUI : MonoBehaviour
{
    // Kept so the existing panel prefab keeps its references; the menu itself is drawn below.
    public Button[] bagButtons;
    public Button[] chestButtons;
    public Button closeButton;
    public UIText moneyLabel;
    public UIText chestLabel;
    public UIText messageLabel;

    internal const string TreasureLocation = "FishingTreasure";
    private const string StardropId = "object_434";
    private const float Width = 880f, Height = 680f;
    private const int ChestSlots = 36;
    /// <summary>Chest: four lid frames after the first and the menu, five ticks each.</summary>
    private const float LidTicks = 5f, OpeningTicks = 25f;
    /// <summary>The corners of the two InventoryMenus, from the menu's own.</summary>
    private static readonly Vector2 ChestCorner = new(32f, 0f), BagCorner = new(36f, 312f), Trash = new(884f, 312f);
    private static readonly Rect Swatches = new(20f, -124f, 756f, 28f);

    // DiscreteColorPicker.getColorFromSelection; the first is bare wood.
    private static readonly Color32[] Colors =
    {
        new(0, 0, 0, 255), new(85, 85, 255, 255), new(119, 191, 255, 255), new(0, 170, 170, 255), new(0, 234, 175, 255),
        new(0, 170, 0, 255), new(159, 236, 0, 255), new(255, 234, 18, 255), new(255, 167, 18, 255), new(255, 105, 18, 255),
        new(255, 0, 0, 255), new(135, 0, 35, 255), new(255, 173, 199, 255), new(255, 117, 195, 255), new(172, 0, 198, 255),
        new(143, 0, 255, 255), new(89, 11, 142, 255), new(64, 64, 64, 255), new(100, 100, 100, 255), new(200, 200, 200, 255),
        new(254, 254, 254, 255)
    };

    private static PlacedChestUI current;

    private readonly BagCursor bag = new();
    private readonly MenuTicks clock = new();
    private readonly RightHold hold = new();
    private readonly float[] scales = new float[ChestSlots], shakenUntil = new float[ChestSlots];
    private readonly List<(ItemData Item, Vector2 At, float Since)> moving = new();
    private readonly MenuComponent organize = new(new Rect(Width, 0f, 64f, 64f), new Rect(162, 440, 16, 16));
    private readonly MenuComponent fillStacks = new(new Rect(Width, 0f, 64f, 64f), new Rect(103, 469, 16, 16));
    private readonly MenuComponent colorToggle = new(new Rect(Width, 0f, 64f, 64f), new Rect(119, 469, 16, 16));
    private readonly MenuComponent harvestToggle = new(new Rect(Width, 0f, 64f, 64f), new Rect(108, 491, 16, 16));
    private readonly MenuComponent junimoNote = new(new Rect(Width, 0f, 64f, 64f), new Rect(331, 374, 15, 14));
    private readonly MenuComponent ok = new(new Rect(884f, 448f, 64f, 64f), new Rect(128, 256, 64, 64), 1f);
    private OnlineGameState game;
    private string chestId;
    private bool treasure, lidded;
    /// <summary>JunimoNoteMenu.GetBundleRewards: the room whose rewards are shown, -1 for those of every finished room.</summary>
    private int? rewardArea;
    private OnlineChest rewards;
    private Action rewardsClosed;
    /// <summary>LibraryMuseum's reward menu: what waited as it opened, each in its place.</summary>
    private OnlineMuseumReward[] museumRewards;
    /// <summary>ItemGrabMenu.poof, where a book or a recipe was read.</summary>
    private HudSprite poof;
    private float openedAt, junimoPulse;
    private int openedFrame;

    public bool IsOpen => gameObject.activeSelf;

    private bool IsShown => !lidded || (Time.unscaledTime - openedAt) * 60f >= OpeningTicks;

    public void Initialize(OnlineGameState owner)
    {
        game = owner;
        bag.Online = owner;
        foreach (Transform child in transform) child.gameObject.SetActive(false);
        foreach (Graphic graphic in GetComponents<Graphic>()) graphic.enabled = false;
        gameObject.SetActive(false);
    }

    /// <param name="sound">
    /// Chest.checkForAction: "openChest", or "doorCreak" for a fridge, and the lid opens before the menu; null for the boxes
    /// of buildings and machines, which show it at once.
    /// </param>
    public void Open(string id, string sound = "openChest")
    {
        if (sound != null) GameAudio.Play(sound);
        lidded = sound != null;
        chestId = id;
        rewardArea = null;
        museumRewards = null;
        treasure = CurrentChest()?.location == TreasureLocation;
        if (treasure) lidded = false;
        Show();
    }

    /// <summary>JunimoNoteMenu.openRewardsMenu and CommunityCenter's "MissedRewards": each place gives one bundle's reward.</summary>
    internal void OpenRewards(int area, Action closed)
    {
        lidded = false;
        treasure = true;
        chestId = null;
        rewardArea = area;
        museumRewards = null;
        rewardsClosed = closed;
        Show();
    }

    /// <summary>"Museum_Collect": left clicks take the rewards one by one, any order; the rest waits at Gunther's.</summary>
    internal void OpenMuseumRewards()
    {
        lidded = false;
        treasure = true;
        chestId = null;
        rewardArea = null;
        museumRewards = game.Snapshot?.museumRewards ?? Array.Empty<OnlineMuseumReward>();
        Show();
    }

    private bool ShowsRewards => rewardArea != null || museumRewards != null;

    private void Show()
    {
        openedAt = Time.unscaledTime;
        openedFrame = Time.frameCount;
        moving.Clear();
        poof = null;
        Array.Clear(shakenUntil, 0, shakenUntil.Length);
        current = this;
        gameObject.SetActive(true);
    }

    /// <summary>Closed from outside (night, another room): what is on the cursor goes into the bag, as emergencyShutDown.</summary>
    public void Close()
    {
        if (!IsOpen) return;
        bag.Stow();
        Leave();
    }

    private void Leave()
    {
        GameAudio.Play("bigDeSelect");
        if (lidded) GameAudio.Play("doorCreakReverse");
        InputController.SuppressWorldUseAfterModal();
        if (treasure && !ShowsRewards && CurrentChest() != null) game.ChestAction("leave", chestId, false, 0, 0, null);
        gameObject.SetActive(false);
        chestId = null;
        museumRewards = null;
        if (rewardArea == null) return;
        rewardArea = null;
        Action closed = rewardsClosed;
        rewardsClosed = null;
        closed?.Invoke();
    }

    public void Refresh()
    {
        if (IsOpen && !treasure && CurrentChest() == null) Close();
    }

    /// <summary>Chest.currentLidFrame of a chest in the world, 0 shut to 4 open; only the one in use stands open.</summary>
    internal static int LidFrame(string id) => current == null || !current.IsOpen || current.chestId != id ? 0
        : Mathf.Clamp((int)((Time.unscaledTime - current.openedAt) * 60f / LidTicks), 0, 4);

    /// <summary>Chest.playerChoiceColor, or null for bare wood.</summary>
    internal static Color? Tint(int color) => color > 0 && color < Colors.Length ? Colors[color] : null;

    private OnlineChest CurrentChest()
    {
        if (rewardArea is int area) return Rewards(area);
        if (museumRewards != null) return MuseumRewards();
        var chests = game == null || game.Snapshot == null ? null : game.Snapshot.chests;
        return chests == null ? null : Array.Find(chests, chest => chest != null && chest.id == chestId);
    }

    /// <summary>The rewards still waiting as a chest: a place's number is that of its bundle's turn.</summary>
    private OnlineChest Rewards(int area)
    {
        var bundles = game == null ? null : game.Snapshot?.bundles;
        rewards ??= new OnlineChest();
        var stacks = new List<OnlineStack>();
        foreach (var bundle in Pending(bundles, area))
            stacks.Add(new OnlineStack { slot = stacks.Count, itemId = bundle.rewardId, amount = bundle.rewardAmount });
        rewards.slots = stacks.ToArray();
        return rewards;
    }

    private OnlineChest MuseumRewards()
    {
        rewards ??= new OnlineChest();
        var stacks = new List<OnlineStack>();
        for (int i = 0; i < museumRewards.Length; i++)
            if (IsWaiting(museumRewards[i]))
                stacks.Add(new OnlineStack { slot = i, itemId = MuseumItem(museumRewards[i]), amount = Mathf.Max(1, museumRewards[i].amount) });
        rewards.slots = stacks.ToArray();
        return rewards;
    }

    private bool IsWaiting(OnlineMuseumReward reward) =>
        Array.Exists(game.Snapshot?.museumRewards ?? Array.Empty<OnlineMuseumReward>(), entry => entry.key == reward.key);

    /// <summary>A recipe is shown by what it makes: Ancient Seeds (499) is the museum's only one.</summary>
    private static string MuseumItem(OnlineMuseumReward reward) => string.IsNullOrEmpty(reward.recipe) ? reward.itemId : "object_499";

    private bool IsRecipe(int slot) => museumRewards != null && slot < museumRewards.Length && !string.IsNullOrEmpty(museumRewards[slot].recipe);

    /// <summary>ItemGrabMenu.receiveLeftClick and LibraryMuseum.collectedReward.</summary>
    private void TakeMuseumReward(int slot) => bag.Send(done =>
    {
        var reward = museumRewards == null || slot >= museumRewards.Length ? null : museumRewards[slot];
        if (reward == null || !IsWaiting(reward)) return false;
        game.ClaimMuseumReward(reward.key, BagCursor.Finish(done, () =>
        {
            if (reward.itemId == StardropId)
            {
                // exitThisMenu, and it is eaten on the spot.
                if (IsOpen) Leave();
                LocationManager.LocalFarmerComponent<NetworkPlayerController>()?.PresentStardrop(game.ResolveItem(StardropId)?.GetIcon());
                return;
            }
            bool recipe = !string.IsNullOrEmpty(reward.recipe);
            // With a full bag it stays on the cursor, without a sound.
            string cue = recipe ? "newRecipe" : !string.IsNullOrEmpty(reward.flag) ? "fireball" : bag.Held == null ? "coin" : null;
            if (cue != null) GameAudio.Play(cue);
            if (recipe || !string.IsNullOrEmpty(reward.flag))
                ShowPoof(slot);
        }));
        return true;
    });

    /// <summary>CommunityCenter.bundleRewards of a room, or of all restored rooms (checkForMissedRewards).</summary>
    internal static IEnumerable<OnlineBundle> Pending(OnlineBundleStatus bundles, int area)
    {
        if (bundles?.areas == null || bundles.pendingRewards is not { Length: > 0 } pending) yield break;
        foreach (var room in bundles.areas)
        {
            if (room?.bundles == null || (area < 0 ? !room.complete : room.area != area)) continue;
            foreach (var bundle in room.bundles)
                if (Array.IndexOf(pending, bundle.index) >= 0 && !string.IsNullOrEmpty(bundle.rewardId)) yield return bundle;
        }
    }

    private static OnlineStack Find(OnlineChest chest, int index) =>
        chest?.slots == null ? null : Array.Find(chest.slots, entry => entry != null && entry.slot == index && entry.amount > 0);

    // ── Input ────────────────────────────────────────────────────────────────────────────────

    private void Update()
    {
        if (Time.frameCount == openedFrame || !IsShown) return;
        Keyboard keyboard = Keyboard.current;
        Gamepad pad = Gamepad.current;
        if (keyboard?.deleteKey.wasPressedThisFrame == true) bag.Discard("trash", "trashcan");
        if (pad?.selectButton.wasPressedThisFrame == true && !treasure) OrganizeBag();
        bool leave = keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || GameKeys.Pressed(GameKey.Interact)) ||
            pad?.buttonEast.wasPressedThisFrame == true;
        // canExitOnKey is off for a treasure: only the OK button leaves something in it.
        if (leave && bag.ReadyToClose && (!treasure || ShowsRewards || CurrentChest() == null)) Leave();
    }

    /// <summary>ItemGrabMenu.receiveGamePadButton: Back sorts the bag.</summary>
    private void OrganizeBag()
    {
        GameAudio.Play("Ship");
        bag.Send(done => { game.OrganizeInventory(BagCursor.Finish(done)); return true; });
    }

    private void Order(string action, bool fromChest = false, int slot = 0, int amount = 0, Action succeeded = null) => bag.Send(done =>
    {
        if (CurrentChest() == null) return false;
        game.ChestAction(action, chestId, fromChest, slot, amount, BagCursor.Finish(done, succeeded));
        return true;
    });

    /// <summary>
    /// ItemGrabMenu.receiveLeftClick and receiveRightClick on a place: the chest's stacks go into the bag ("coin"), or to
    /// the cursor when that is full; the bag's go into the chest ("dwop"). A treasure takes nothing.
    /// </summary>
    private bool ClickPlaces(OnlineChest chest, Vector2 mouse, bool left)
    {
        bool half = BagCursor.ShiftHeld;
        // The museum's menu has allowRightClick off.
        if (museumRewards != null && !left) return false;
        int slot = BagCursor.SlotAt(BagCorner, mouse, game.Snapshot.bagSize);
        if (slot >= 0)
        {
            if (treasure || bag.Held != null)
            {
                if (left) bag.ClickSlot(slot);
                else bag.TakeFromSlot(slot, half);
            }
            else if (bag.StackAt(slot) is { } stack)
            {
                GameAudio.Play("dwop");
                Order("quick-move", false, slot, left ? 0 : half ? (stack.amount + 1) / 2 : 1);
            }
            return true;
        }
        slot = BagCursor.SlotAt(ChestCorner, mouse, ChestSlots);
        if (slot < 0) return false;
        if (bag.Held != null)
        {
            if (!treasure) Order("quick-move", false, -1);
        }
        else if (museumRewards != null)
        {
            if (Find(chest, slot) != null) TakeMuseumReward(slot);
        }
        else if (rewardArea is int area && Find(chest, slot) != null)
        {
            // rewardGrabbed marks the whole reward as taken, whichever button took it.
            bag.Send(done =>
            {
                int turn = 0;
                foreach (var bundle in Pending(game.Snapshot.bundles, area))
                {
                    if (turn++ != slot) continue;
                    game.BundleAction("claim", bundle.index, -1, BagCursor.Finish(done, () => GameAudio.Play("coin")));
                    return true;
                }
                return false;
            });
        }
        else if (Find(chest, slot) is { } stack)
            Order("quick-move", true, slot, left ? 0 : half ? (stack.amount + 1) / 2 : 1, () => Taken(stack.itemId, slot));
        return true;
    }

    private void ShowPoof(int slot) => poof = new HudSprite(SheetAnimation.Sheet, new Rect(0f, 320f, 64f, 64f),
        BagCursor.SlotRect(ChestCorner, slot).position + new Vector2(16f, 16f), 1f) { Frames = 8, FrameMs = 50f };

    /// <summary>What a click on some things does at once: a lost book is read, a Stardrop eaten.</summary>
    private void Taken(string itemId, int slot)
    {
        GameAudio.Play(itemId == "object_102" ? "fireball" : "coin");
        if (itemId == "object_102") ShowPoof(slot);
        if (itemId != StardropId || !IsOpen) return;
        var stack = Array.Find(game.Snapshot.inventory, entry => entry != null && entry.itemId == StardropId);
        var player = LocationManager.LocalFarmerComponent<NetworkPlayerController>();
        if (stack == null || player == null) return;
        Leave();
        player.EatFromBag(stack.slot, game.ResolveItem(StardropId));
    }

    private void HandleMouse(OnlineChest chest, Vector2 mouse)
    {
        Event click = Event.current;
        if (click.type != EventType.MouseDown || click.button > 1) return;
        bool left = click.button == 0;
        if (ClickPlaces(chest, mouse, left)) { click.Use(); return; }
        if (!left) return;
        if (ok.Contains(mouse) && bag.ReadyToClose) { click.Use(); Leave(); return; }
        if (BagCursor.TrashRect(Trash).Contains(mouse)) { click.Use(); bag.Discard("trash", "trashcan"); return; }
        if (!treasure && PressButton(chest, mouse)) { click.Use(); return; }
        if (bag.Held == null || new Rect(0f, 0f, Width, Height).Contains(mouse)) return;
        click.Use();
        bag.Discard("drop", "throwDownITem");
    }

    private bool PressButton(OnlineChest chest, Vector2 mouse)
    {
        if (IsPainted(chest))
        {
            if (ShowsColors && Swatches.Contains(mouse))
            {
                GameAudio.Play("coin");
                int color = (int)((mouse.x - Swatches.x) / 36f);
                bag.Send(done =>
                {
                    game.ColorChest(chestId, color, BagCursor.Finish(done));
                    return true;
                });
                return true;
            }
            if (colorToggle.Contains(mouse))
            {
                GameAudio.Play("drumkit6");
                ShowsColors = !ShowsColors;
                return true;
            }
            if (GameMenuPagesUI.ShowsJunimoNote(game.Snapshot) && junimoNote.Contains(mouse))
            {
                if (!bag.ReadyToClose) return true;
                Leave();
                JunimoNoteMenu.Open(game);
                return true;
            }
        }
        else if (FarmMillJunimoView.IsHut(chest) && harvestToggle.Contains(mouse))
        {
            FarmMillJunimoView.ToggleHarvest(chest, game);
            return true;
        }
        if (organize.Contains(mouse))
        {
            GameAudio.Play("Ship");
            Order("organize");
            return true;
        }
        if (!fillStacks.Contains(mouse)) return false;
        GameAudio.Play("Ship");
        ShowFilling(chest);
        Order("fill-stacks");
        return true;
    }

    /// <summary>FillOutStacks: a picture of each stack rises from the bag, and those it joins shake for half a second.</summary>
    private void ShowFilling(OnlineChest chest)
    {
        for (int slot = 0; slot < game.Snapshot.bagSize; slot++)
        {
            if (bag.StackAt(slot) is not { } stack || chest.slots == null) continue;
            bool joins = false;
            foreach (var other in chest.slots)
            {
                if (other == null || other.itemId != stack.itemId || bag.MaxStack(other.itemId) <= 1) continue;
                joins = true;
                if (other.slot >= 0 && other.slot < ChestSlots) shakenUntil[other.slot] = Time.unscaledTime + 0.5f;
            }
            if (joins) moving.Add((game.ResolveItem(stack.itemId), BagCursor.SlotRect(BagCorner, slot).position, Time.unscaledTime));
        }
    }

    /// <summary>Farmer.showChestColorPicker.</summary>
    private static bool ShowsColors
    {
        get => PlayerPrefs.GetInt("chest.colors", 1) != 0;
        set => PlayerPrefs.SetInt("chest.colors", value ? 1 : 0);
    }

    /// <summary>Only the farmer's own wooden chests have colours: a fridge, a machine and a building give no source item.</summary>
    private static bool IsPainted(OnlineChest chest) => chest?.location == "FarmHouse" || chest?.location == "";

    // ── Drawing ──────────────────────────────────────────────────────────────────────────────

    private void OnGUI()
    {
        var chest = CurrentChest();
        if (game == null || game.Snapshot == null || !IsShown) return;
        if (chest == null && !treasure) { Close(); return; }
        Matrix4x4 previous = HudCanvas.Begin(-60);
        try
        {
            if (GameOptions.Is(GameOptions.MenuBackgrounds)) GameMenuPagesUI.DrawBehind();
            StardewUiAtlas.DrawFade(0.5f);
            // The chest's menu stands 64 px lower than the one of a treasure (menuOffsetHack).
            GUI.matrix *= Matrix4x4.Translate(new Vector2(Mathf.Max(0f, (int)(HudCanvas.Width / 2f - Width / 2f)),
                Mathf.Max(136f, (int)(HudCanvas.Height / 2f - Height / 2f) + (treasure ? 0f : 64f))));
            DrawMenu(chest, Event.current.mousePosition);
        }
        finally { HudCanvas.End(previous); }
    }

    private void DrawMenu(OnlineChest chest, Vector2 mouse)
    {
        float ticks = clock.Next();
        bool repaint = Event.current.type == EventType.Repaint;
        PlaceButtons(chest);
        if (!repaint) { HandleMouse(chest, mouse); return; }
        if (hold.Repeats(ticks) && !bag.IsBusy) ClickPlaces(chest, mouse, false);

        // MenuWithInventory.draw.
        bag.DrawTrash(Trash, mouse, ticks, falls: false);
        StardewUiAtlas.DrawGameMenuFrame(new Rect(-20f, 264f, Width, 288f));
        ok.Hover(mouse, ticks * 1.25f);
        ok.Draw();
        ItemData hovered = bag.DrawSlots(BagCorner, mouse, ticks);
        string instead = bag.HoverText, title = null;

        DrawPointer(new Vector2(-64f, 420f), new Vector2(-40f, 360f), new Rect(4, 372, 8, 11));
        DrawPointer(new Vector2(-72f, 80f), new Vector2(-52f, 20f), new Rect(treasure && !ShowsRewards ? 137 : 127, 412, 10, 11));
        StardewUiAtlas.DrawGameMenuFrame(new Rect(-24f, -72f, Width, 320f));
        if (DrawChestSlots(chest, mouse, ticks) is ItemData inChest)
        {
            (hovered, instead) = (inChest, null);
            // Object.getDescription and DisplayName of a recipe.
            if (IsRecipe(BagCursor.SlotAt(ChestCorner, mouse, ChestSlots)))
                (title, instead) = ("Công thức " + inChest.displayName, "Học cách chế tạo " + inChest.displayName + ".");
        }
        for (int i = moving.Count - 1; i >= 0; i--)
        {
            var (item, at, since) = moving[i];
            float age = Time.unscaledTime - since;
            if (age >= 0.15f) moving.RemoveAt(i);
            else ItemMenuDrawing.Draw(at - new Vector2(0f, age * 128f), item, 1, 1f, 1f - age / 0.15f, details: false, shadow: false);
        }

        string text = treasure ? null : DrawButtons(chest, mouse, ticks, hovered);
        int refund = BagCursor.TrashRect(Trash).Contains(mouse) ? bag.Refund() : 0;
        Vector2 corner = BagCursor.ScreenCorner();
        if (hovered != null) ItemTooltip.Draw(hovered, corner.x, corner.y, bag.Held != null, title: title, instead: instead);
        else if (text != null) GameText.DrawTooltip(null, text, corner.x, corner.y);
        else if (refund > 0) GameText.DrawTooltip("Giá thu hồi", null, corner.x, corner.y, null, refund);
        if (poof != null)
        {
            poof.Draw(Vector2.zero);
            if (!poof.Advance(ticks / 60f)) poof = null;
        }
        bag.DrawHeld(mouse - new Vector2(8f, 8f));
    }

    /// <summary>RepositionSideButtons: from the organize button up, 80 px apart, or 72 from four on.</summary>
    private void PlaceButtons(OnlineChest chest)
    {
        bool painted = IsPainted(chest), note = painted && GameMenuPagesUI.ShowsJunimoNote(game.Snapshot);
        float apart = note ? 72f : 80f, y = 162f;
        organize.Bounds.y = y;
        fillStacks.Bounds.y = y - apart;
        colorToggle.Bounds.y = harvestToggle.Bounds.y = y - apart * 2f;
        junimoNote.Bounds.y = y - apart * 3f;
    }

    private string DrawButtons(OnlineChest chest, Vector2 mouse, float ticks, ItemData hovered)
    {
        string text = null;
        bool painted = IsPainted(chest);
        if (painted)
        {
            if (colorToggle.Hover(mouse, ticks, 0.25f)) text = "Chọn màu rương";
            colorToggle.Draw();
            if (ShowsColors) DrawColors(chest.color);
        }
        else if (FarmMillJunimoView.IsHut(chest))
        {
            harvestToggle.Source = new Rect(FarmMillJunimoView.HarvestIsOff(chest) ? 124 : 108, 491, 16, 16);
            harvestToggle.Hover(mouse, ticks, 0.25f);
            harvestToggle.Draw();
        }
        if (organize.Hover(mouse, ticks, 0.25f)) text = "Sắp xếp";
        organize.Draw();
        if (fillStacks.Hover(mouse, ticks, 0.25f)) text = "Thêm vào các chồng đã có";
        fillStacks.Draw();
        if (!painted || !GameMenuPagesUI.ShowsJunimoNote(game.Snapshot)) return text;
        if (junimoNote.Contains(mouse)) text = "Gói vật phẩm Trung tâm Cộng đồng";
        junimoPulse = hovered != null && JunimoNoteMenu.Wants(game.Snapshot.bundles, hovered.itemId) ? junimoPulse + ticks * 1000f / 60f : 0f;
        junimoNote.Scale = junimoNote.BaseScale + Mathf.Sin(junimoPulse / 100f) / 4f;
        junimoNote.Draw();
        return text;
    }

    /// <summary>The menu's little sign on the left: a tab lying on its side with a picture on it.</summary>
    private static void DrawPointer(Vector2 at, Vector2 picture, Rect source)
    {
        Matrix4x4 matrix = GUI.matrix;
        foreach (var (y, piece) in new[] { (at.y, new Rect(16, 368, 12, 16)), (at.y - 32f, new Rect(21, 368, 11, 16)) })
        {
            GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(at.x, y, 0f), Quaternion.Euler(0f, 0f, 270f), Vector3.one);
            StardewUiAtlas.DrawCursorsSprite(new Rect(0f, 0f, piece.width * 4f, piece.height * 4f), piece);
        }
        GUI.matrix = matrix;
        StardewUiAtlas.DrawCursorsSprite(new Rect(picture.x, picture.y, source.width * 4f, source.height * 4f), source);
    }

    /// <summary>InventoryMenu.draw and hover for the chest.</summary>
    private ItemData DrawChestSlots(OnlineChest chest, Vector2 mouse, float ticks)
    {
        ItemData hovered = null;
        for (int i = 0; i < ChestSlots; i++) StardewUiAtlas.DrawMenuTile(10, BagCursor.SlotRect(ChestCorner, i));
        for (int i = 0; i < ChestSlots; i++)
        {
            Rect cell = BagCursor.SlotRect(ChestCorner, i);
            var stack = Find(chest, i);
            bool over = cell.Contains(mouse);
            scales[i] = over && stack != null ? Mathf.Min(Mathf.Max(1f, scales[i]) + 0.025f * ticks, 1.1f) : Mathf.Max(1f, scales[i] - 0.025f * ticks);
            if (stack == null || game.ResolveItem(stack.itemId) is not ItemData item) continue;
            Vector2 shake = Time.unscaledTime < shakenUntil[i]
                ? new Vector2(UnityEngine.Random.Range(-1, 2), UnityEngine.Random.Range(-1, 2)) : Vector2.zero;
            if (IsRecipe(i)) ItemMenuDrawing.DrawRecipe(cell.position + shake, item, scales[i]);
            else ItemMenuDrawing.Draw(cell.position + shake, item, stack.amount, scales[i]);
            if (over) hovered = item;
        }
        return hovered;
    }

    /// <summary>DiscreteColorPicker.draw, with the chest itself beside it.</summary>
    private void DrawColors(int selected)
    {
        var box = new Rect(0f, -144f, 796f, 68f);
        StardewUiAtlas.DrawTextureBox(box, StardewUiAtlas.MenuTiles, StardewUiAtlas.MenuBoxSourceRect, new Color32(211, 211, 211, 255), 1f);
        for (int i = 0; i < Colors.Length; i++)
        {
            var swatch = new Rect(Swatches.x + i * 36f, Swatches.y, 28f, 28f);
            if (i == 0) StardewUiAtlas.DrawCursorsSprite(swatch, new Rect(295, 503, 7, 7));
            else StardewUiAtlas.DrawSheet(Texture2D.whiteTexture, swatch, new Rect(0, 0, 4, 4), Colors[i]);
            if (i == selected)
                StardewUiAtlas.DrawTextureBox(new Rect(swatch.x - 4f, swatch.y - 4f, 36f, 36f), StardewUiAtlas.Cursors, new Rect(375, 357, 3, 3), Color.black, 4f, false);
        }
        Texture2D sheet = game.InventoryUi == null ? null : game.InventoryUi.CraftablesAtlas;
        var at = new Vector2(box.xMax + 20f, box.y - 48f);
        foreach (var (source, top, tint) in PlacedPlayerChest.Pieces(selected, 0))
            StardewUiAtlas.DrawSheet(sheet, new Rect(at.x, at.y + top * 4f, 64f, source.height * 4f), new Rect(source.x, source.y, source.width, source.height), tint);
    }
}
