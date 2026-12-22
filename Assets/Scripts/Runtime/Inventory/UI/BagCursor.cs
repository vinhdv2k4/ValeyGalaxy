using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// InventoryMenu with the item on the cursor and the trash can, in HUD pixels: the inventory page, the crafting page
/// and every menu over the bag use it. The server decides and keeps the held item (OnlineCraftingStatus.Held); clicks go
/// to it one after the other.
/// </summary>
internal sealed class BagCursor
{
    private const int MaxWaiting = 8;
    private const float LidStep = 180f / 48f, LidBack = 7.5f;
    private static readonly Color DimGray = new(105f / 255f, 105f / 255f, 105f / 255f);
    private static readonly string[] Keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=" };

    private readonly Queue<Func<Action, bool>> waiting = new();
    private readonly float[] scales = new float[InventoryModel.MaxCapacity];
    private bool busy;
    private float lidAngle;

    internal OnlineGameState Online { get; set; }
    internal OnlineGameSnapshot Snapshot => Online == null ? null : Online.Snapshot;
    internal OnlineStack Held => Snapshot?.crafting?.Held;
    /// <summary>readyToClose: the menu stays open while an item is on the cursor (or on its way there).</summary>
    internal bool ReadyToClose => !busy && waiting.Count == 0 && Held == null;
    internal bool IsBusy => busy;
    /// <summary>What came into the bag but is still being shown elsewhere: its slot and how many of it are not drawn yet.</summary>
    internal (int Slot, int Amount)? HiddenItem { get; set; }
    internal bool IsHidden(int slot) => HiddenItem is { } hidden && hidden.Slot == slot && StackAt(slot) is { } stack && stack.amount <= hidden.Amount;

    internal static bool ShiftHeld => Keyboard.current?.leftShiftKey.isPressed == true;

    // ── Orders ───────────────────────────────────────────────────────────────────────────────

    /// <summary>Clicks wait for each other: every change needs the server's answer to the one before.</summary>
    internal void Send(Func<Action, bool> order)
    {
        if (waiting.Count >= MaxWaiting) return;
        waiting.Enqueue(order);
        Next();
    }

    private void Next()
    {
        while (!busy && waiting.Count > 0)
        {
            busy = true;
            if (waiting.Dequeue()(() => { busy = false; Next(); })) return;
            busy = false;
        }
    }

    internal static Action<string> Finish(Action done, Action succeeded = null) => error =>
    {
        if (error == null) succeeded?.Invoke();
        else HudToast.ShowError(error);
        done();
    };

    /// <summary>emergencyShutDown: what is held goes into the bag, or on the ground when that is full.</summary>
    internal void Stow()
    {
        waiting.Clear();
        if (Online == null || !busy && Held == null) return;
        Send(done =>
        {
            if (Held == null) return false;
            Online.MoveHeldItem("stow", -1, false, Finish(done));
            return true;
        });
    }

    internal int MaxStack(string itemId) => Mathf.Max(1, Online.ResolveItem(itemId)?.maxStackSize ?? 1);

    internal OnlineStack StackAt(int slot) => StackAt(Snapshot, slot);

    internal static OnlineStack StackAt(OnlineGameSnapshot snapshot, int slot) =>
        Array.Find(snapshot?.inventory ?? Array.Empty<OnlineStack>(), stack => stack != null && stack.slot == slot && stack.amount > 0);

    /// <summary>InventoryMenu.leftClick: "dwop" for a stack picked up, "stoneStep" for one put down.</summary>
    internal void ClickSlot(int slot) => Send(done =>
    {
        var held = Held;
        if (Snapshot == null || held == null && StackAt(slot) == null) return false;
        GameAudio.Play(held == null ? "dwop" : "stoneStep");
        Online.MoveHeldItem("click", slot, false, Finish(done));
        return true;
    });

    /// <summary>
    /// InventoryMenu.rightClick: on the rod or a slingshot what is held goes on, or with an empty hand what is on comes
    /// off (Tool.attach); else one more of the stack, with Shift half of it.
    /// </summary>
    internal void TakeFromSlot(int slot, bool half) => Send(done =>
    {
        var there = Snapshot == null ? null : StackAt(slot);
        if (there == null) return false;
        var held = Held;
        if (CanAttach(Online.ResolveItem(there.itemId), held?.itemId) is bool attaches)
        {
            // FishingRod.canThisBeAttached(null) is true: an empty hand never picks the tool up this way.
            if (!attaches) return false;
            GameAudio.Play(held == null ? "dwop" : "button1");
            Online.MoveHeldItem("attach", slot, false, Finish(done));
            return true;
        }
        if (held != null && (held.itemId != there.itemId || held.amount >= MaxStack(held.itemId))) return false;
        GameAudio.Play("dwop");
        Online.MoveHeldItem("take", slot, half, Finish(done));
        return true;
    });

    /// <summary>Tool.canThisBeAttached; null when the slot's item is no tool with places for attachments.</summary>
    private bool? CanAttach(ItemData tool, string held)
    {
        if (tool is SlingshotData)
            return held == null ? SlingshotPouch.Loaded != null : Snapshot.CanLoadAmmo(held);
        if (tool == null || tool.kind != PlayerItemKind.FishingRod) return null;
        var rod = Snapshot.fishingRod;
        if (rod == null) return false;
        if (held == null) return rod.bait != null || rod.tackle != null;
        return FishingRodGear.IsBait(held) && rod.HoldsBait || FishingRodGear.IsTackle(held) && rod.HoldsTackle && Held.amount == 1;
    }

    /// <summary>
    /// InventoryPage: Shift and click sends the stack to the other rows of the bag, or puts a ring, hat or boots on when
    /// that place is free.
    /// </summary>
    internal void ShiftClick(int slot) => Send(done =>
    {
        if (Snapshot == null || Held != null || StackAt(slot) is not { } there) return false;
        string worn = there.amount != 1 ? null : FreePlace(there.itemId);
        if (worn != null) PlayWorn(worn);
        else if (HasRoom(there, slot < 12 ? 12 : 0, slot < 12 ? Snapshot.bagSize : 12)) GameAudio.Play("stoneStep");
        Online.MoveHeldItem("shift", slot, false, Finish(done));
        return true;
    });

    private string FreePlace(string itemId)
    {
        foreach (EquipmentSlot place in Enum.GetValues(typeof(EquipmentSlot)))
            if (EquipmentSlots.Fits(place, itemId) && Online.EquippedItem(place) == null) return EquipmentSlots.Key(place);
        return null;
    }

    private bool HasRoom(OnlineStack stack, int first, int last)
    {
        for (int i = first; i < Mathf.Min(last, Snapshot.bagSize); i++)
            if (StackAt(i) is not { } other || other.itemId == stack.itemId && other.amount < MaxStack(stack.itemId)) return true;
        return false;
    }

    /// <summary>
    /// InventoryPage.receiveLeftClick on an equipment slot: what is held goes on, what was worn comes to the cursor, or
    /// with Shift and an empty hand into the bag.
    /// </summary>
    internal void Equip(EquipmentSlot place, bool toBag) => Send(done =>
    {
        var held = Held;
        if (Snapshot == null || (held == null ? Online.EquippedItem(place) == null : held.amount != 1 || !EquipmentSlots.Fits(place, held.itemId)))
            return false;
        if (held != null) PlayWorn(EquipmentSlots.Key(place));
        else
        {
            GameAudio.Play("dwop");
            if (toBag && Array.Exists(Range(Snapshot.bagSize), slot => StackAt(slot) == null)) GameAudio.Play("stoneStep");
        }
        Online.MoveHeldItem("equip", -1, toBag, Finish(done), EquipmentSlots.Key(place));
        return true;
    });

    private static int[] Range(int count)
    {
        var slots = new int[count];
        for (int i = 0; i < count; i++) slots[i] = i;
        return slots;
    }

    private void PlayWorn(string place)
    {
        GameAudio.Play(place == "hat" ? "grassyStep" : place == "boots" ? "sandyStep" : "crit");
        if (place == "boots") Online.StartCoroutine(Again("sandyStep"));
    }

    private static System.Collections.IEnumerator Again(string sound)
    {
        yield return new WaitForSecondsRealtime(0.15f);
        GameAudio.Play(sound);
    }

    internal void Discard(string action, string sound) => Send(done =>
    {
        var held = Held;
        if (held == null || !CanBeTrashed(held.itemId, action == "drop")) return false;
        GameAudio.Play(sound);
        Online.MoveHeldItem(action, -1, false, Finish(done));
        return true;
    });

    /// <summary>Item.canBeTrashed; tools, weapons among them, cannot be dropped on the ground.</summary>
    private static bool CanBeTrashed(string itemId, bool drop)
    {
        var item = ItemCatalogInfo.Get(itemId);
        if (item?.isTool == true || item?.category == "Keepsake") return false;
        return ItemCatalogInfo.ObjectOf(itemId).Index is not (460 or 911) &&
            (!drop || !itemId.StartsWith("weapon_", StringComparison.Ordinal));
    }

    // ── Slots ────────────────────────────────────────────────────────────────────────────────

    /// <summary>InventoryMenu's slot by the menu's corner: 64 px apart, rows 4 px more; the first row of the farmer's own page 12 px higher.</summary>
    internal static Rect SlotRect(Vector2 menu, int slot, bool own = false)
    {
        int row = slot / 12;
        return new Rect(menu.x + slot % 12 * 64f, menu.y + row * 64f + (row - 1) * 4f - (own && row == 0 ? 12f : 0f), 64f, 64f);
    }

    internal static int SlotAt(Vector2 menu, Vector2 mouse, int size, bool own = false)
    {
        for (int i = 0; i < size; i++) if (SlotRect(menu, i, own).Contains(mouse)) return i;
        return -1;
    }

    /// <summary>InventoryMenu.draw and hover: the tiles, the locked ones, the key labels and the items; gives the item under the mouse.</summary>
    /// <param name="own">playerInventory: key labels, and the first row a little higher.</param>
    /// <param name="locked">showGrayedOutSlots: the slots the bag does not have yet are dark.</param>
    /// <param name="highlight">highlightMethod: the others are faint and have no hover.</param>
    internal ItemData DrawSlots(Vector2 menu, Vector2 mouse, float ticks, bool own = false, bool locked = true,
        Func<OnlineStack, bool> highlight = null)
    {
        ItemData hovered = null;
        HoverText = null;
        var snapshot = Snapshot;
        int size = snapshot?.bagSize ?? 12;
        for (int i = 0; i < scales.Length; i++)
        {
            Rect cell = SlotRect(menu, i, own);
            StardewUiAtlas.DrawMenuTile(10, cell);
            if (locked && i >= size) StardewUiAtlas.DrawMenuTilesSprite(cell, StardewUiAtlas.MenuTileRect(57), new Color(1f, 1f, 1f, 0.5f));
            if (!own || i >= Keys.Length || Gamepad.current?.wasUpdatedThisFrame == true) continue;
            // Game1.tinyFont is not in the content: the small font at half its size, as on the toolbar.
            float width = GameText.Measure(Keys[i], GameText.Face.Small, 0.5f);
            GameText.DrawAt(new Vector2(cell.x + 32f - width / 2f, cell.y - 15f), Keys[i], GameText.Face.Small,
                i == SelectedTool ? Color.red : DimGray, GameText.Shadow.None, 0.5f);
        }
        for (int i = 0; i < size; i++)
        {
            Rect cell = SlotRect(menu, i, own);
            var stack = IsHidden(i) ? null : StackAt(snapshot, i);
            bool over = cell.Contains(mouse), lit = stack != null && (highlight == null || highlight(stack));
            scales[i] = over && lit ? Mathf.Min(Mathf.Max(1f, scales[i]) + 0.025f * ticks, 1.1f) : Mathf.Max(1f, scales[i] - 0.025f * ticks);
            if (stack == null) continue;
            var item = Online.ResolveItem(stack.itemId);
            if (item == null) continue;
            ItemMenuDrawing.Draw(cell.position, item, stack.amount - (HiddenItem is { } hidden && hidden.Slot == i ? hidden.Amount : 0), scales[i], lit ? 1f : 0.25f, shadow: lit);
            if (!over || !lit) continue;
            hovered = item;
            if (item is SlingshotData) HoverText = PouchText(item);
        }
        return hovered;
    }

    /// <summary>getHoverBoxText of the item under the mouse, or null for its description.</summary>
    internal string HoverText { get; private set; }

    /// <summary>Slingshot.getHoverBoxText: what a click with the held item would load, or what is loaded.</summary>
    private string PouchText(ItemData slingshot)
    {
        if (Held is { } held)
            return Snapshot.CanLoadAmmo(held.itemId) ? $"Nạp {slingshot.displayName} bằng {Online.ResolveItem(held.itemId)?.displayName}" : null;
        return SlingshotPouch.Loaded is { amount: > 0 } ammo ? "Đã nạp " + Online.ResolveItem(ammo.itemId)?.displayName : null;
    }

    private static int SelectedTool => LocationManager.LocalFarmerComponent<PlayerInventory>()?.SelectedIndex ?? -1;

    /// <summary>The held item 16 px right and below the mouse.</summary>
    internal void DrawHeld(Vector2 mouse)
    {
        if (Held is { } held && Online.ResolveItem(held.itemId) is ItemData item)
            ItemMenuDrawing.Draw(mouse + new Vector2(16f, 16f), item, held.amount, 1f);
    }

    // ── Trash can ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The can, and its lid turning about (60, 40), a 48th of a half turn each tick the mouse is on it. With
    /// <paramref name="falls"/> (InventoryPage) it falls back faster, closing with a "thudStep".
    /// </summary>
    internal void DrawTrash(Vector2 can, Vector2 mouse, float ticks, bool falls)
    {
        bool over = TrashRect(can).Contains(mouse);
        if (ticks > 0f)
        {
            if (over && lidAngle <= 0f) GameAudio.Play("trashcanlid");
            float before = lidAngle;
            lidAngle = Mathf.Clamp(lidAngle + (over ? LidStep : falls ? -LidBack : -LidStep) * ticks, 0f, 90f);
            if (falls && before > 0f && lidAngle <= 0f) GameAudio.Play("thudStep");
        }
        int level = Snapshot?.trashCanLevel ?? 0;
        StardewUiAtlas.DrawCursorsSprite(new Rect(can.x, can.y, 72f, 104f), StardewUiAtlas.TrashCanBody(level));
        Matrix4x4 matrix = GUI.matrix;
        GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(can.x + 60f, can.y + 40f, 0f), Quaternion.Euler(0f, 0f, lidAngle), Vector3.one);
        StardewUiAtlas.DrawCursorsSprite(new Rect(-64f, -40f, 72f, 40f), StardewUiAtlas.TrashCanLid(level));
        GUI.matrix = matrix;
    }

    internal static Rect TrashRect(Vector2 can) => new(can.x, can.y, 64f, 104f);

    /// <summary>Utility.getTrashReclamationPrice of what is held, as the server pays it; 0 for none.</summary>
    internal int Refund()
    {
        if (Held is not { } held || held.itemId.StartsWith("big_craftable_", StringComparison.Ordinal) ||
            held.itemId.StartsWith("furniture_", StringComparison.Ordinal)) return 0;
        return (int)(held.amount * (Mathf.Max(0, ItemCatalogInfo.SellPrice(held.itemId)) * (double)(0.15f * Snapshot.trashCanLevel)));
    }

    /// <summary>Tooltips stop at the edge of the screen, not of the menu.</summary>
    internal static Vector2 ScreenCorner() => GUI.matrix.inverse.MultiplyPoint3x4(new Vector3(Screen.width, Screen.height, 0f));
}
