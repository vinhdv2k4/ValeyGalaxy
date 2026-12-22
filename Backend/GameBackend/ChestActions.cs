public sealed record ChestQuickMoveRequest(Guid RequestId, string? ChestId, bool FromChest, int Slot, int Amount);
public sealed record ChestRequest(Guid RequestId, string? ChestId);
public sealed record ChestColorRequest(Guid RequestId, string? ChestId, int Color);

/// <summary>
/// Chest menu actions: clicking a stack sends it to the other side (stacking onto matching items
/// first), "fill stacks" tops up items the chest already holds, "organize" sorts the chest and "color" paints it.
/// </summary>
public static partial class GameStateEndpoints
{
    private static void MapChestActions(WebApplication app)
    {
        app.MapPost("/api/game/chests/quick-move", async (HttpRequest request, ChestQuickMoveRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => QuickMove(doc, input, catalog)));
        app.MapPost("/api/game/chests/fill-stacks", async (HttpRequest request, ChestRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => FillChestStacks(doc, input, catalog)));
        app.MapPost("/api/game/chests/organize", async (HttpRequest request, ChestRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => OrganizeChest(doc, input, catalog)));
        app.MapPost("/api/game/chests/color", async (HttpRequest request, ChestColorRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ColorChest(doc, input)));
        app.MapPost("/api/game/chests/leave", async (HttpRequest request, ChestRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => LeaveTreasure(doc)));
    }

    /// <summary>What a fishing treasure holds until it is taken out: a chest that only gives.</summary>
    internal const string TreasureLocation = "FishingTreasure";
    private const int ChestColors = 21;
    private const string LostBook = "object_102";

    /// <summary>ItemGrabMenu's colour picker: only for the farmer's own wooden chests.</summary>
    private static string? ColorChest(StateDocument doc, ChestColorRequest input)
    {
        var chest = OpenChest(doc, input.ChestId);
        if (chest == null) return "Không tìm thấy rương.";
        if (chest.Location is FridgeLocation or MiniFridgeLocation or AutoGrabberLocation or TreasureLocation ||
            IsBuildingChestLocation(chest.Location)) return "Rương này không đổi màu được.";
        if (ChestReachError(doc, chest) is string far) return far;
        if (input.Color is < 0 or >= ChestColors) return "Màu không hợp lệ.";
        chest.Color = input.Color;
        return null;
    }

    /// <summary>
    /// The treasure menu closed: what was left in it falls to the ground (ItemGrabMenu.DropRemainingItems), so nothing is
    /// lost; a lost book goes to the library all the same.
    /// </summary>
    private static string? LeaveTreasure(StateDocument doc)
    {
        var chest = doc.Chests.Find(entry => entry.Location == TreasureLocation);
        if (chest == null) return null;
        foreach (var stack in chest.Slots.ToList())
        {
            if (stack.ItemId == LostBook) FindLostBooks(doc, stack.Amount);
            else if (!DropHeldItem(doc, stack)) return "Không thể thả đồ ở đây.";
            chest.Slots.Remove(stack);
        }
        doc.Chests.Remove(chest);
        return null;
    }

    /// <summary>Farmer.foundArtifact(102): a lost book goes straight to the library.</summary>
    private static void FindLostBooks(StateDocument doc, int amount) =>
        doc.Progress.LostBooksFound = Math.Min(21, doc.Progress.LostBooksFound + amount);

    /// <summary>
    /// Chest.checkForAction: a chest is used standing next to it. The fridge is used in the farmhouse
    /// kitchen; building boxes (Mill, Junimo hut, Auto-Grabber) are checked when they are opened, and
    /// chests from the old storage screen have no place yet.
    /// </summary>
    private static string? ChestReachError(StateDocument doc, ChestEntry chest)
    {
        // A Mini-Fridge only stands in the farmhouse.
        if (chest.Location is FridgeLocation or MiniFridgeLocation)
            return WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, "FarmHouse") ? null : "Hãy vào nhà để dùng tủ lạnh.";
        // The Mill's and Junimo Hut's boxes open at the building, an Auto-Grabber where it stands.
        if (chest.Location is MillKind or JunimoHutKind)
        {
            var building = doc.Progress.RanchHomes.Find(home => home.Id == chest.Id);
            return building != null && NearBuilding(doc, building) ? null : "Hãy đến gần công trình.";
        }
        if (chest.Location == AutoGrabberLocation)
        {
            var grabber = doc.Progress.PlacedObjects.Find(placed => placed.Id == chest.Id);
            return grabber != null && NearObject(doc, grabber.Location, grabber.X, grabber.Y) ? null : "Hãy lại gần máy tự gom.";
        }
        if (string.IsNullOrEmpty(chest.Location) || chest.Location == TreasureLocation || IsBuildingChestLocation(chest.Location)) return null;
        return WorldSessionEndpoints.IsPlayerNear(doc.UserId, chest.Location, chest.TileX, chest.TileY, ChestReach)
            ? null : "Hãy lại gần rương.";
    }

    /// <summary>Tiles from the chest; the client opens it from 2.2, the rest covers presence lag.</summary>
    private const float ChestReach = 4f;

    private static ChestEntry? OpenChest(StateDocument doc, string? chestId) =>
        Guid.TryParse(chestId, out Guid id) ? doc.Chests.Find(chest => chest.Id == id) : null;

    /// <summary>Adds up to <paramref name="amount"/> onto matching stacks, then into the lowest empty slots.</summary>
    private static int PutInto(List<StackEntry> target, int size, string itemId, int amount, int maxStack)
    {
        int moved = 0;
        foreach (var stack in target.Where(s => s.ItemId == itemId && s.Amount < maxStack).OrderBy(s => s.Slot))
        {
            int put = Math.Min(amount - moved, maxStack - stack.Amount);
            stack.Amount += put;
            moved += put;
            if (moved == amount) return moved;
        }
        for (int slot = 0; slot < size && moved < amount; slot++)
        {
            if (target.Any(s => s.Slot == slot)) continue;
            int put = Math.Min(amount - moved, maxStack);
            target.Add(new StackEntry { Slot = slot, ItemId = itemId, Amount = put });
            moved += put;
        }
        return moved;
    }

    private static string? QuickMove(StateDocument doc, ChestQuickMoveRequest input, IItemCatalog catalog)
    {
        var chest = OpenChest(doc, input.ChestId);
        if (chest == null) return "Không tìm thấy rương.";
        if (ChestReachError(doc, chest) is string far) return far;
        bool treasure = chest.Location == TreasureLocation;
        if (treasure && !input.FromChest) return "Không bỏ đồ vào đây được.";
        if (!input.FromChest && input.Slot < 0) return PutHeldInto(doc, chest, catalog);
        var source = input.FromChest ? chest.Slots : doc.Inventory;
        var target = input.FromChest ? doc.Inventory : chest.Slots;
        int targetSize = input.FromChest ? doc.BagSize : ChestSize;
        var from = source.Find(s => s.Slot == input.Slot);
        if (from == null || !catalog.TryGet(from.ItemId, out var item)) return "Ô này đang trống.";
        int amount = input.Amount <= 0 ? from.Amount : Math.Min(input.Amount, from.Amount);
        int moved;
        if (treasure && from.ItemId == LostBook) FindLostBooks(doc, moved = amount);
        else
        {
            moved = PutInto(target, targetSize, from.ItemId, amount, Math.Max(1, item.MaxStack));
            if (moved == 0 && input.FromChest && doc.Progress.HeldItem == null)
            {
                // ItemGrabMenu: what a full bag does not take stays on the cursor.
                doc.Progress.HeldItem = new StackEntry { Slot = -1, ItemId = from.ItemId, Amount = amount };
                moved = amount;
            }
            if (moved == 0) return input.FromChest ? "Túi đồ đã đầy." : "Rương đã đầy.";
            if (treasure) RecordFind(doc.Progress, item);
        }
        from.Amount -= moved;
        if (from.Amount == 0) source.Remove(from);
        if (treasure && source.Count == 0) doc.Chests.Remove(chest);
        return null;
    }

    /// <summary>Chest.grabItemFromInventory with the item on the cursor (bag slot -1); what does not fit stays held.</summary>
    private static string? PutHeldInto(StateDocument doc, ChestEntry chest, IItemCatalog catalog)
    {
        if (doc.Progress.HeldItem is not { } held || !catalog.TryGet(held.ItemId, out var item)) return "Bạn không cầm vật phẩm nào.";
        int moved = PutInto(chest.Slots, ChestSize, held.ItemId, held.Amount, Math.Max(1, item.MaxStack));
        if (moved == 0) return "Rương đã đầy.";
        held.Amount -= moved;
        if (held.Amount == 0) doc.Progress.HeldItem = null;
        return null;
    }

    private static string? FillChestStacks(StateDocument doc, ChestRequest input, IItemCatalog catalog)
    {
        var chest = OpenChest(doc, input.ChestId);
        if (chest == null) return "Không tìm thấy rương.";
        if (chest.Location == TreasureLocation) return "Rương này chỉ để lấy đồ ra.";
        if (ChestReachError(doc, chest) is string far) return far;
        var wanted = chest.Slots.Select(s => s.ItemId).ToHashSet(StringComparer.Ordinal);
        foreach (var stack in doc.Inventory.Where(s => wanted.Contains(s.ItemId)).OrderBy(s => s.Slot).ToList())
        {
            if (!catalog.TryGet(stack.ItemId, out var item) || item.IsTool) continue;
            int moved = PutInto(chest.Slots, ChestSize, stack.ItemId, stack.Amount, Math.Max(1, item.MaxStack));
            stack.Amount -= moved;
            if (stack.Amount == 0) doc.Inventory.Remove(stack);
        }
        return null;
    }

    private static string? OrganizeChest(StateDocument doc, ChestRequest input, IItemCatalog catalog)
    {
        var chest = OpenChest(doc, input.ChestId);
        if (chest == null) return "Không tìm thấy rương.";
        if (chest.Location == TreasureLocation) return "Rương này chỉ để lấy đồ ra.";
        if (ChestReachError(doc, chest) is string far) return far;
        var organized = Organized(chest.Slots, ChestSize, catalog);
        if (organized == null) return "Rương đã đầy.";
        chest.Slots.Clear();
        chest.Slots.AddRange(organized);
        return null;
    }
}
