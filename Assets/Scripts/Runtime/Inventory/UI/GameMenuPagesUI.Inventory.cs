using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>InventoryPage: the bag, what is worn, the farmer and the farm's figures.</summary>
public sealed partial class GameMenuPagesUI
{
    private static readonly Vector2 Bag = new(56f, 72f), PageTrash = new(901f, 328f);
    private static readonly Rect PortraitArea = new(152f, 384f, 64f, 96f);
    /// <summary>InventoryPage.equipmentIcons with the tile of an empty place; shirts and pants are no items here.</summary>
    private static readonly (EquipmentSlot? Place, float X, float Y, int Empty)[] EquipmentPlaces =
    {
        (EquipmentSlot.Hat, 256f, 320f, 42), (EquipmentSlot.LeftRing, 48f, 320f, 41), (EquipmentSlot.RightRing, 48f, 384f, 41),
        (EquipmentSlot.Boots, 48f, 448f, 40), (null, 256f, 384f, 69), (null, 256f, 448f, 68)
    };

    private readonly BagCursor bag = new();
    private readonly float[] equipmentScale = { 1f, 1f, 1f, 1f, 1f, 1f };
    private readonly MenuComponent organize = new(new Rect(880f, 106f, 64f, 64f), new Rect(162, 440, 16, 16));
    private readonly MenuComponent junimoNote = new(new Rect(880f, 32f, 64f, 64f), new Rect(331, 374, 15, 14));
    private float junimoPulse;
    private readonly RightHold hold = new();
    private bool organizing;

    /// <summary>InventoryPage.receiveKeyPress and receiveGamePadButton.</summary>
    private void UpdateInventoryKeys()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.deleteKey.wasPressedThisFrame) bag.Discard("trash", "trashcan");
            for (int i = 0; i < 12; i++)
            {
                if (!GameKeys.Pressed(GameKey.Slot1 + i)) continue;
                (inventory as IInventoryController)?.SelectSlot(i);
                GameAudio.Play("toolSwap");
            }
        }
        if (Gamepad.current?.selectButton.wasPressedThisFrame == true) Organize();
    }

    /// <summary>
    /// ShouldShowJunimoNoteIcon: from when the bundles can be read until the Community Center is whole, and again from the
    /// first look at the abandoned JojaMart's note until its bundle is done; never for a Joja member.
    /// </summary>
    internal static bool ShowsJunimoNote(OnlineGameSnapshot snapshot) =>
        snapshot?.bundles is { canRead: true, areas: { Length: > 0 } } && snapshot.milestones?.HasSeen("JojaMember") != true &&
        (!TownCommunityCenterFacade.IsComplete(snapshot) ||
         snapshot.milestones?.HasSeen("hasSeenAbandonedJunimoNote") == true && !snapshot.milestones.HasSeen("ccMovieTheater"));

    private void DrawInventory()
    {
        bag.Online = online;
        bool repaint = Event.current.type == EventType.Repaint;
        if (!repaint && Snapshot != null) HandleInventory();
        else if (hold.Repeats(ticks) && !bag.IsBusy && Snapshot != null &&
            BagCursor.SlotAt(Bag, mouse, Snapshot.bagSize, own: true) is >= 0 and int under) bag.TakeFromSlot(under, BagCursor.ShiftHeld);

        StardewUiAtlas.DrawHorizontalPartition(264f, Width);
        ItemData hovered = bag.DrawSlots(Bag, mouse, ticks, own: true);
        string hoverText = null;
        bool wanted = repaint && hovered != null && JunimoNoteMenu.Wants(Snapshot?.bundles, hovered.itemId);

        for (int i = 0; i < EquipmentPlaces.Length; i++)
        {
            var (place, x, y, empty) = EquipmentPlaces[i];
            var bounds = new Rect(x, y, 64f, 64f);
            ItemData worn = place == null || online == null ? null : online.EquippedItem(place.Value);
            if (bounds.Contains(mouse))
            {
                if (worn != null) hovered = worn;
                equipmentScale[i] = Mathf.Min(equipmentScale[i] + 0.05f * ticks, 1.1f);
            }
            equipmentScale[i] = Mathf.Max(1f, equipmentScale[i] - 0.025f * ticks);
            StardewUiAtlas.DrawMenuTile(worn != null ? 10 : empty, bounds);
            if (worn != null) ItemMenuDrawing.Draw(bounds.position, worn, 1, equipmentScale[i]);
        }

        DrawFarmer(new Vector2(120f, 320f), new Vector2(152f, 352f), 0);
        DrawFarmLines();

        // performHoverAction: a later place under the mouse has the last word.
        if (PortraitArea.Contains(mouse)) hoverText = $"Cấp {FarmerLevel(Snapshot)}\n{FarmerTitle(Snapshot)}";
        int refund = 0;
        if (BagCursor.TrashRect(PageTrash).Contains(mouse) && Snapshot != null && (refund = bag.Refund()) > 0) hoverText = "Giá thu hồi";
        if (organize.Hover(mouse, ticks)) hoverText = "Sắp xếp";
        organize.Draw();
        bag.DrawTrash(PageTrash, mouse, ticks, falls: true);

        bool junimo = ShowsJunimoNote(Snapshot);
        if (junimo && junimoNote.Contains(mouse)) hoverText = "Gói vật phẩm Trung tâm Cộng đồng";
        bag.DrawHeld(mouse);
        if (repaint)
        {
            if (refund > 0) GameText.DrawTooltip(hoverText, null, corner.x, corner.y, null, refund);
            else if (hoverText != null) GameText.DrawTooltip(null, hoverText, corner.x, corner.y);
            else if (hovered != null) ItemTooltip.Draw(hovered, corner.x, corner.y, bag.Held != null, instead: bag.HoverText);
        }
        if (!junimo) return;
        junimoPulse = wanted ? junimoPulse + ticks * 1000f / 60f : repaint ? 0f : junimoPulse;
        junimoNote.Scale = junimoNote.BaseScale + Mathf.Sin(junimoPulse / 100f) / 4f;
        junimoNote.Draw();
    }

    /// <summary>InventoryPage.receiveLeftClick and receiveRightClick.</summary>
    private void HandleInventory()
    {
        Event current = Event.current;
        if (current.type != EventType.MouseDown || current.button > 1) return;
        bool left = current.button == 0, shift = BagCursor.ShiftHeld;
        int slot = BagCursor.SlotAt(Bag, mouse, Snapshot.bagSize, own: true);
        if (slot >= 0)
        {
            current.Use();
            if (!left) bag.TakeFromSlot(slot, shift);
            else if (bag.ReadyToClose && bag.StackAt(slot) is { itemId: StardropId }) EatStardrop(slot);
            else if (shift && bag.Held == null) bag.ShiftClick(slot);
            else bag.ClickSlot(slot);
            return;
        }
        if (!left) return;
        foreach (var (place, x, y, _) in EquipmentPlaces)
        {
            if (place == null || !new Rect(x, y, 64f, 64f).Contains(mouse)) continue;
            current.Use();
            bag.Equip(place.Value, shift);
            return;
        }
        if (organize.Clicked()) Organize();
        else if (ShowsJunimoNote(Snapshot) && bag.ReadyToClose && junimoNote.Clicked())
        {
            OnlineGameState owner = online;
            closeMenu?.Invoke();
            JunimoNoteMenu.Open(owner);
        }
        else if (BagCursor.TrashRect(PageTrash).Contains(mouse))
        {
            current.Use();
            bag.Discard("trash", "trashcan");
        }
        else if (bag.Held != null && !new Rect(0f, -64f, Width, Height).Contains(mouse))
        {
            current.Use();
            bag.Discard("drop", "throwDownITem");
        }
    }

    private const string StardropId = "object_434";

    private void EatStardrop(int slot)
    {
        ItemData stardrop = online.ResolveItem(StardropId);
        var player = LocationManager.LocalFarmerComponent<NetworkPlayerController>();
        if (stardrop == null || player == null) return;
        GameAudio.Play("smallSelect");
        closeMenu?.Invoke();
        player.EatFromBag(slot, stardrop);
    }

    /// <summary>ItemGrabMenu.organizeItemsInList; what is on the cursor stays there.</summary>
    private void Organize()
    {
        if (online == null || organizing) return;
        GameAudio.Play("Ship");
        organizing = true;
        bag.Send(done =>
        {
            online.OrganizeInventory(BagCursor.Finish(() => { organizing = false; done(); }));
            return true;
        });
    }

    /// <summary>The farmer over Game1.daybg, or nightbg and a blue shade from 19:00.</summary>
    private void DrawFarmer(Vector2 background, Vector2 at, int frame)
    {
        bool night = (FarmDayClock.Instance?.TimeOfDay ?? 600) >= 1900;
        Texture2D picture = characterSheet == null ? null : characterSheet.Background(night);
        if (picture != null) StardewUiAtlas.DrawSheet(picture, new Rect(background.x, background.y, 128f, 192f), new Rect(0, 0, picture.width, picture.height));
        FarmerPortrait.Draw(farmer, Snapshot?.equipment?.hat, at, frame, night);
    }

    private void DrawFarmLines()
    {
        if (profile == null) return;
        const float right = 576f;
        DrawCentered(profile.PlayerName, 184f, 528f);
        DrawCentered(FarmTitle(profile.FarmName), right, 332f);
        DrawCentered($"Tiền hiện có: {profile.CurrentFunds:N0}g", right, 392f);
        DrawCentered($"Tổng thu nhập: {profile.TotalEarnings:N0}g", right, 452f);

        float half = Mathf.Max(64f, GameText.Measure(profile.PlayerName ?? "", GameText.Face.Dialogue) / 2f), pet = 0f;
        // Nothing before the pet is adopted, as getPet is null.
        var milestones = Snapshot?.milestones;
        string petName = string.IsNullOrEmpty(milestones?.pet) ? null : milestones.petName;
        if (!string.IsNullOrEmpty(petName))
        {
            bool cat = milestones.pet == "cat";
            int breed = Mathf.Clamp(milestones.petBreed, 0, 2);
            GameText.DrawAt(new Vector2(352f + half, 528f), petName, GameText.Face.Dialogue);
            DrawShadowed(new Rect(288f + half, 524f, 64f, 64f), new Rect((cat ? 160 : 208) + breed * 16, 208, 16, 16));
            pet = Mathf.Max(64f, GameText.Measure(petName, GameText.Face.Dialogue));
        }
        string horse = Snapshot?.horse?.name?.TrimEnd();
        if (string.IsNullOrEmpty(horse)) return;
        GameText.DrawAt(new Vector2(416f + half + pet, 528f), horse, GameText.Face.Dialogue);
        DrawShadowed(new Rect(360f + half + pet, 524f, 64f, 64f), new Rect(193, 192, 16, 16));
    }

    /// <summary>Utility.drawWithShadow: 35% black, 4 px left and down.</summary>
    private static void DrawShadowed(Rect at, Rect source)
    {
        StardewUiAtlas.DrawCursorsSprite(new Rect(at.x - 4f, at.y + 4f, at.width, at.height), source, new Color(0f, 0f, 0f, 0.35f));
        StardewUiAtlas.DrawCursorsSprite(at, source);
    }
}
