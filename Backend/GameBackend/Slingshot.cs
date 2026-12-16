public sealed record LoadSlingshotRequest(Guid RequestId, int Slot);

public static partial class GameStateEndpoints
{
    // Slingshot.canThisBeAttached (1.5): quặng, than, gỗ, đá (378-390), đạn nổ (441) cùng mọi trứng,
    // trái cây và rau củ; quặng phóng xạ (909) không phải là đạn. Sát thương do client tính như mọi
    // đòn đánh trong hầm mỏ; server chỉ giữ số đạn.
    internal static readonly HashSet<string> SlingshotAmmo = new(StringComparer.Ordinal)
    {
        "wood", "stone", "copper_ore", "iron_ore", "gold_ore", "coal", "object_386", "object_441"
    };

    // Nhóm "Crop" của catalog gồm cả hoa hướng dương (bản gốc xếp hoa ở nhóm -80, không bắn được).
    private const string Sunflower = "object_421";

    internal static readonly HashSet<string> Slingshots = new(StringComparer.Ordinal)
    {
        "weapon_32", "weapon_33", "weapon_34"
    };

    internal static bool IsSlingshotAmmo(string itemId, IItemCatalog? catalog) =>
        SlingshotAmmo.Contains(itemId) || catalog != null && catalog.TryGet(itemId, out var item) &&
        (item.Category is "Egg" or "Fruit" or "Vegetable" || item.Category == "Crop" && itemId != Sunflower);

    private static bool CarriesSlingshot(StateDocument doc) =>
        doc.Inventory.Any(stack => Slingshots.Contains(stack.ItemId) && stack.Amount > 0);

    /// <summary>
    /// Đạn nằm trong túi của chạc ná (Slingshot.attachments[0]): thả đạn lên ná để nạp, chuột
    /// phải ná để tháo; mỗi phát bắn lấy một viên từ túi.
    /// </summary>
    private static void MapSlingshot(WebApplication app)
    {
        app.MapPost("/api/game/slingshot/load", async (HttpRequest request, LoadSlingshotRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => LoadSlingshot(doc, input, catalog)));
        app.MapPost("/api/game/slingshot/unload", async (HttpRequest request, BackpackRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => UnloadSlingshot(doc, catalog)));
        app.MapPost("/api/game/slingshot/fire", async (HttpRequest request, ConsumeFoodRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!CarriesSlingshot(doc)) return "Bạn không có chạc ná.";
                var pouch = doc.Progress.SlingshotAmmo;
                if (pouch == null || pouch.Amount < 1 || pouch.ItemId != input.ItemId)
                    return "Chạc ná chưa nạp đạn.";
                if (--pouch.Amount <= 0) doc.Progress.SlingshotAmmo = null;
                return null;
            }));
    }

    /// <summary>
    /// Slingshot.attach: cùng loại thì dồn vào túi (tối đa một chồng), khác loại thì đổi chỗ, đạn
    /// cũ quay về ô vừa lấy đạn mới.
    /// </summary>
    private static string? LoadSlingshot(StateDocument doc, LoadSlingshotRequest input, IItemCatalog catalog)
    {
        if (!CarriesSlingshot(doc)) return "Bạn cần mang theo chạc ná.";
        var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
        if (stack == null || stack.Amount < 1) return "Ô túi đồ trống.";
        if (!IsSlingshotAmmo(stack.ItemId, catalog)) return "Món này không làm đạn cho chạc ná được.";
        var pouch = doc.Progress.SlingshotAmmo;
        if (pouch != null && pouch.ItemId == stack.ItemId)
        {
            int room = (catalog.TryGet(stack.ItemId, out var ammo) ? ammo.MaxStack : 999) - pouch.Amount;
            int moved = Math.Min(room, stack.Amount);
            if (moved <= 0) return "Túi đạn đã đầy.";
            pouch.Amount += moved;
            TakeFromSlot(doc, stack, moved);
            return null;
        }
        doc.Progress.SlingshotAmmo = new StackEntry { ItemId = stack.ItemId, Amount = stack.Amount };
        doc.Inventory.Remove(stack);
        return ReturnToBag(doc, pouch, input.Slot, catalog);
    }

    private static string? UnloadSlingshot(StateDocument doc, IItemCatalog catalog)
    {
        var pouch = doc.Progress.SlingshotAmmo;
        if (pouch == null) return "Chạc ná chưa nạp đạn.";
        if (!catalog.TryGet(pouch.ItemId, out var item) ||
            !CanAdd(doc.Inventory, pouch.ItemId, pouch.Amount, item.MaxStack, doc.BagSize))
            return GameErrors.BagFull;
        doc.Progress.SlingshotAmmo = null;
        Add(doc.Inventory, pouch.ItemId, pouch.Amount, item.MaxStack, doc.BagSize);
        return null;
    }
}
