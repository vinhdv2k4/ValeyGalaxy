/// <summary>What the farmer wears: two rings, boots and a hat (Farmer.leftRing, rightRing, boots, hat).</summary>
public sealed class EquipmentState
{
    public string? LeftRing { get; set; }
    public string? RightRing { get; set; }
    public string? Boots { get; set; }
    public string? Hat { get; set; }
}

/// <summary>Moves bag slot <paramref name="FromSlot"/> into an equipment slot, or (FromSlot -1) takes it off.</summary>
/// <param name="Slot">"leftRing", "rightRing", "boots" or "hat".</param>
public sealed record EquipRequest(Guid RequestId, string? Slot, int FromSlot);

/// <summary>Which items go in which equipment slot.</summary>
public static class EquipmentRules
{
    public static readonly string[] Slots = ["leftRing", "rightRing", "boots", "hat"];

    public static bool IsRing(string itemId) =>
        itemId.StartsWith("object_", StringComparison.Ordinal) && int.TryParse(itemId[7..], out int index) &&
        GameObjectData.TryGet(index, out var info) && info.Type == "Ring";

    public static bool Fits(string slot, string itemId) => slot switch
    {
        "leftRing" or "rightRing" => IsRing(itemId),
        "boots" => itemId.StartsWith("boot_", StringComparison.Ordinal),
        "hat" => itemId.StartsWith("hat_", StringComparison.Ordinal),
        _ => false
    };

    public static string? Get(EquipmentState equipment, string slot) => slot switch
    {
        "leftRing" => equipment.LeftRing,
        "rightRing" => equipment.RightRing,
        "boots" => equipment.Boots,
        "hat" => equipment.Hat,
        _ => null
    };

    public static void Set(EquipmentState equipment, string slot, string? itemId)
    {
        switch (slot)
        {
            case "leftRing": equipment.LeftRing = itemId; break;
            case "rightRing": equipment.RightRing = itemId; break;
            case "boots": equipment.Boots = itemId; break;
            case "hat": equipment.Hat = itemId; break;
        }
    }
}

public static partial class GameStateEndpoints
{
    private static void MapEquipment(WebApplication app)
    {
        app.MapPost("/api/game/equip", async (HttpRequest request, EquipRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => Equip(doc, input, catalog)));
    }

    /// <summary>
    /// InventoryPage.receiveLeftClick on an equipment slot: the held item goes on and whatever was
    /// worn comes back into the bag (into the same slot when that empties); an empty hand takes it off.
    /// </summary>
    private static string? Equip(StateDocument doc, EquipRequest input, IItemCatalog catalog)
    {
        string slot = input.Slot ?? "";
        if (!EquipmentRules.Slots.Contains(slot)) return "Ô trang bị không hợp lệ.";
        var equipment = doc.Progress.Equipment;
        string? worn = EquipmentRules.Get(equipment, slot);
        ItemDefinition? wornItem = null;
        if (worn != null && !catalog.TryGet(worn, out wornItem)) wornItem = null;

        if (input.FromSlot < 0)
        {
            if (worn == null || wornItem == null) return "Ô này đang trống.";
            if (!CanAdd(doc.Inventory, worn, 1, wornItem.MaxStack, doc.BagSize)) return GameErrors.BagFull;
            Add(doc.Inventory, worn, 1, wornItem.MaxStack, doc.BagSize);
            EquipmentRules.Set(equipment, slot, null);
            return null;
        }

        var stack = doc.Inventory.Find(s => s.Slot == input.FromSlot);
        if (stack == null || stack.Amount < 1) return "Ô túi đồ trống.";
        if (!EquipmentRules.Fits(slot, stack.ItemId)) return "Món này không trang bị vào ô đó được.";
        string putOn = stack.ItemId;
        stack.Amount--;
        if (stack.Amount <= 0) doc.Inventory.Remove(stack);
        if (wornItem != null)
        {
            if (doc.Inventory.All(s => s.Slot != input.FromSlot))
                doc.Inventory.Add(new StackEntry { Slot = input.FromSlot, ItemId = worn!, Amount = 1 });
            else if (CanAdd(doc.Inventory, worn!, 1, wornItem.MaxStack, doc.BagSize))
                Add(doc.Inventory, worn!, 1, wornItem.MaxStack, doc.BagSize);
            else return GameErrors.BagFull;
        }
        EquipmentRules.Set(equipment, slot, putOn);
        return null;
    }
}
