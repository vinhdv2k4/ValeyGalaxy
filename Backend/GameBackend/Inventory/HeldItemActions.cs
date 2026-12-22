/// <summary>
/// What the inventory page does with the item on the cursor besides moving it between slots
/// (InventoryPage.receiveLeftClick, InventoryMenu.rightClick, Tool.attach), and the order of ItemGrabMenu.organizeItemsInList.
/// </summary>
public static partial class GameStateEndpoints
{
    private const int BagRow = 12;

    /// <summary>
    /// InventoryMenu.rightClick on a rod or slingshot: what is held goes on and the piece before it comes to the cursor;
    /// an empty hand takes the bait off, then the tackle (FishingRod.attach, Slingshot.attach).
    /// </summary>
    private static string? AttachHeld(StateDocument doc, StackEntry? tool, IItemCatalog catalog)
    {
        var held = doc.Progress.HeldItem;
        if (tool?.ItemId == "fishing_rod") return AttachToRod(doc.Progress.FishingRod, doc, held, catalog);
        if (tool == null || !Slingshots.Contains(tool.ItemId)) return "Món này không gắn được gì.";
        var pouch = doc.Progress.SlingshotAmmo;
        if (held == null)
        {
            if (pouch == null) return "Chạc ná chưa nạp đạn.";
            doc.Progress.SlingshotAmmo = null;
            doc.Progress.HeldItem = OnCursor(pouch);
            return null;
        }
        if (!IsSlingshotAmmo(held.ItemId, catalog)) return "Món này không làm đạn cho chạc ná được.";
        doc.Progress.HeldItem = StackOnto(held, pouch, catalog);
        doc.Progress.SlingshotAmmo = held;
        return null;
    }

    private static string? AttachToRod(FishingRodState rod, StateDocument doc, StackEntry? held, IItemCatalog catalog)
    {
        if (held == null)
        {
            if (rod.Bait != null)
            {
                doc.Progress.HeldItem = OnCursor(rod.Bait);
                rod.Bait = null;
                return null;
            }
            if (rod.TakeOffTackle() is not { } tackle) return "Cần câu không gắn món đó.";
            doc.Progress.HeldItem = tackle;
            return null;
        }
        if (FishingGear.IsBait(held.ItemId))
        {
            if (!FishingGear.HoldsBait(rod)) return "Cần câu này không gắn được mồi (cần Fiberglass trở lên).";
            doc.Progress.HeldItem = StackOnto(held, rod.Bait, catalog);
            rod.Bait = held;
            return null;
        }
        if (!FishingGear.IsTackle(held.ItemId)) return "Món này không gắn được vào cần câu.";
        if (!FishingGear.HoldsTackle(rod)) return "Chỉ cần câu Iridium mới gắn được phao.";
        if (held.Amount > 1) return "Chỉ gắn được một phao.";
        doc.Progress.HeldItem = SwapTackle(rod, held.ItemId);
        return null;
    }

    private static StackEntry OnCursor(StackEntry stack) => new() { Slot = -1, ItemId = stack.ItemId, Amount = stack.Amount };

    /// <summary>What was attached joins the new stack; gives back what does not fit, or the whole of another kind.</summary>
    private static StackEntry? StackOnto(StackEntry placed, StackEntry? before, IItemCatalog catalog)
    {
        if (before == null) return null;
        if (before.ItemId != placed.ItemId) return OnCursor(before);
        int max = catalog.TryGet(placed.ItemId, out var item) ? Math.Max(1, item.MaxStack) : 999;
        int total = placed.Amount + before.Amount;
        placed.Amount = Math.Min(max, total);
        return total > placed.Amount ? new StackEntry { Slot = -1, ItemId = placed.ItemId, Amount = total - placed.Amount } : null;
    }

    /// <summary>
    /// InventoryPage.receiveLeftClick on an equipment slot: the held item goes on and what was worn comes to the cursor;
    /// with an empty hand and Shift (<paramref name="toBag"/>) it goes straight into the first empty slot.
    /// </summary>
    private static string? EquipHeld(StateDocument doc, string? target, bool toBag)
    {
        if (target == null || !EquipmentRules.Slots.Contains(target)) return "Ô trang bị không hợp lệ.";
        var held = doc.Progress.HeldItem;
        string? worn = EquipmentRules.Get(doc.Progress.Equipment, target);
        if (held == null && worn == null) return "Ô này đang trống.";
        if (held != null && (held.Amount != 1 || !EquipmentRules.Fits(target, held.ItemId)))
            return "Món này không trang bị vào ô đó được.";
        EquipmentRules.Set(doc.Progress.Equipment, target, held?.ItemId);
        doc.Progress.HeldItem = worn == null ? null : new StackEntry { Slot = -1, ItemId = worn, Amount = 1 };
        if (held != null || !toBag) return null;
        for (int slot = 0; slot < doc.BagSize; slot++)
        {
            if (doc.Inventory.Any(stack => stack.Slot == slot)) continue;
            doc.Inventory.Add(new StackEntry { Slot = slot, ItemId = worn!, Amount = 1 });
            doc.Progress.HeldItem = null;
            break;
        }
        return null;
    }

    /// <summary>
    /// A bag slot clicked with Shift: a ring, hat or boots goes on where nothing is worn, anything else to the other rows
    /// (from the first row below it, from the rest to the first row), onto the first empty slot or stack of its kind;
    /// without one it stays on the cursor.
    /// </summary>
    private static string? ShiftClickSlot(StateDocument doc, StackEntry? there, int slot, IItemCatalog catalog)
    {
        if (doc.Progress.HeldItem != null) return "Hãy đặt món đang cầm xuống trước.";
        if (there == null) return "Ô này đang trống.";
        doc.Inventory.Remove(there);
        there.Slot = -1;
        foreach (string target in EquipmentRules.Slots)
        {
            if (there.Amount != 1 || !EquipmentRules.Fits(target, there.ItemId) ||
                EquipmentRules.Get(doc.Progress.Equipment, target) != null) continue;
            EquipmentRules.Set(doc.Progress.Equipment, target, there.ItemId);
            return null;
        }
        int max = catalog.TryGet(there.ItemId, out var item) ? Math.Max(1, item.MaxStack) : there.Amount;
        int first = slot < BagRow ? BagRow : 0, last = slot < BagRow ? doc.BagSize : Math.Min(BagRow, doc.BagSize);
        doc.Progress.HeldItem = there;
        for (int i = first; i < last; i++)
        {
            var other = doc.Inventory.Find(stack => stack.Slot == i);
            if (other == null)
            {
                there.Slot = i;
                doc.Inventory.Add(there);
            }
            else if (max > 1 && other.ItemId == there.ItemId && other.Amount < max)
            {
                int put = Math.Min(there.Amount, max - other.Amount);
                other.Amount += put;
                there.Amount -= put;
                if (there.Amount > 0) return null;
            }
            else continue;
            doc.Progress.HeldItem = null;
            return null;
        }
        return null;
    }

    /// <summary>Item.canBeTrashed: not the farmer's own tools, the pendant, the horse flute or anything lent for a quest.</summary>
    private static bool CanBeTrashed(ItemDefinition item) =>
        !item.IsTool && item.Id is not ("object_191" or "object_460" or "object_911") && item.Category != "Keepsake";

    // ── ItemGrabMenu.organizeItemsInList ─────────────────────────────────────────────────────

    /// <summary>
    /// The tools first, as they lie; then equal stacks joined and everything sorted by Item.CompareTo: the category number
    /// from high to low, the type and name, the better quality, the smaller stack. Null when it does not fit.
    /// </summary>
    private static List<StackEntry>? Organized(IEnumerable<StackEntry> stacks, int size, IItemCatalog catalog)
    {
        var tools = new List<StackEntry>();
        var items = new List<(StackEntry Stack, ItemDefinition? Item)>();
        foreach (var stack in stacks.OrderBy(entry => entry.Slot))
        {
            var item = catalog.TryGet(stack.ItemId, out var known) ? known : null;
            if (item is { IsTool: true } or { Category: "Weapon" }) { tools.Add(OnCursor(stack)); continue; }
            int left = stack.Amount, max = Math.Max(1, item?.MaxStack ?? 999);
            foreach (var (other, _) in items)
            {
                if (left == 0 || max == 1 || other.ItemId != stack.ItemId || other.Amount >= max) continue;
                int put = Math.Min(left, max - other.Amount);
                other.Amount += put;
                left -= put;
            }
            if (left > 0) items.Add((new StackEntry { Slot = -1, ItemId = stack.ItemId, Amount = left }, item));
        }
        var organized = tools.Concat(items
            .OrderByDescending(entry => SortCategory(entry.Stack.ItemId, entry.Item))
            .ThenBy(entry => SortName(entry.Stack.ItemId, entry.Item), StringComparer.InvariantCulture)
            .ThenByDescending(entry => SortQuality(entry.Stack.ItemId))
            .ThenBy(entry => entry.Stack.Amount).Select(entry => entry.Stack)).ToList();
        if (organized.Count > size) return null;
        for (int slot = 0; slot < organized.Count; slot++) organized[slot].Slot = slot;
        return organized;
    }

    /// <summary>Item.getCategorySortValue; clothes (-100) would count as -94.</summary>
    private static int SortCategory(string itemId, ItemDefinition? item) =>
        EquipmentRules.IsRing(itemId) ? -96
        : itemId.StartsWith("hat_", StringComparison.Ordinal) ? -95
        : itemId.StartsWith("boot_", StringComparison.Ordinal) ? -97
        : itemId.StartsWith("furniture_", StringComparison.Ordinal) ? -24
        : itemId.StartsWith("big_craftable_", StringComparison.Ordinal) ? -9
        : item?.ObjectCategory is int known and not 0 ? known
        : item?.Category == "Fish" ? -4 : 0;

    private static string SortName(string itemId, ItemDefinition? item)
    {
        string baseId = itemId.Split('@')[0];
        string type = item != null && GameObjectData.IndexOf(item) is int index && index >= 0 &&
            GameObjectData.TryGet(index, out var info) ? info.Type : "";
        // The names of qualities ("(Bạc)") are ours: the plain item's name decides.
        string name = item?.Name ?? baseId;
        int label = itemId.Contains('@') ? name.LastIndexOf(" (", StringComparison.Ordinal) : -1;
        return type + (label > 0 ? name[..label] : name) + " " + baseId;
    }

    private static int SortQuality(string itemId) =>
        itemId.LastIndexOf('@') is int at && at > 0 && int.TryParse(itemId[(at + 1)..], out int quality) ? quality : 0;
}
