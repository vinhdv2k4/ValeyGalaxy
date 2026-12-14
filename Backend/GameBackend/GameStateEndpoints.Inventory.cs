using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

/// <summary>The bag, chests, crafting and moving items between them.</summary>
public static partial class GameStateEndpoints
{
    private static void MapInventory(WebApplication app)
    {
        app.MapPost("/api/game/chests", async (HttpRequest request, CreateChestRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                var name = input.Name?.Trim() ?? "";
                if (name.Length is < 1 or > 24 || doc.Chests.Count(c => c.Location != FridgeLocation && !IsBuildingChestLocation(c.Location)) >= 20)
                    return "Tên hoặc giới hạn rương không hợp lệ.";
                if (!ValidChestTile(doc, input.Location, input.TileX, input.TileY))
                    return "Hãy đặt rương trên sàn nhà.";
                if (doc.Chests.Any(c => c.Location == input.Location &&
                                        c.TileX == input.TileX && c.TileY == input.TileY))
                    return "Ô này đã có rương.";
                // A chest crafted at the crafting page is used first; otherwise 50 wood.
                if (TakeItems(doc.Inventory, "big_craftable_130", 1))
                {
                    doc.Chests.Add(new ChestEntry
                    {
                        Id = Guid.NewGuid(), Name = name, Location = input.Location!,
                        TileX = input.TileX, TileY = input.TileY
                    });
                    return null;
                }
                int wood = doc.Inventory.Where(s => s.ItemId == "wood").Sum(s => s.Amount);
                if (wood < ChestWoodCost) return "Cần 50 gỗ để chế tạo rương.";
                int remaining = ChestWoodCost;
                foreach (var stack in doc.Inventory.Where(s => s.ItemId == "wood").ToArray())
                {
                    int take = Math.Min(remaining, stack.Amount);
                    stack.Amount -= take;
                    remaining -= take;
                    if (stack.Amount == 0) doc.Inventory.Remove(stack);
                    if (remaining == 0) break;
                }
                doc.Chests.Add(new ChestEntry
                {
                    Id = Guid.NewGuid(), Name = name, Location = input.Location!,
                    TileX = input.TileX, TileY = input.TileY
                });
                return null;
            }));

        // Chests created by the older storage screen have no world position.
        // Their owner can place each one once, preserving its contents.
        app.MapPost("/api/game/chests/{id:guid}/place",
            async (HttpRequest request, Guid id, PlaceChestRequest input, GameDb db) =>
                await Change(request, db, input.RequestId, doc =>
                {
                    var chest = doc.Chests.Find(c => c.Id == id);
                    if (chest == null) return "Không tìm thấy rương.";
                    if (!string.IsNullOrEmpty(chest.Location)) return "Rương đã được đặt rồi.";
                    if (!ValidChestTile(doc, input.Location, input.TileX, input.TileY))
                        return "Hãy đặt rương trên sàn nhà.";
                    if (doc.Chests.Any(c => c.Location == input.Location &&
                                            c.TileX == input.TileX && c.TileY == input.TileY))
                        return "Ô này đã có rương.";
                    chest.Location = input.Location!;
                    chest.TileX = input.TileX;
                    chest.TileY = input.TileY;
                    return null;
                }));

        app.MapPost("/api/game/transfer", async (HttpRequest request, TransferRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => Transfer(doc, input, catalog)));

        app.MapPost("/api/game/inventory/swap", async (HttpRequest request, SwapSlotsRequest input,
            GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (input.FromSlot < 0 || input.FromSlot >= doc.BagSize ||
                    input.ToSlot < 0 || input.ToSlot >= doc.BagSize || input.FromSlot == input.ToSlot)
                    return "Ô túi đồ không hợp lệ.";
                var from = doc.Inventory.Find(s => s.Slot == input.FromSlot);
                var to = doc.Inventory.Find(s => s.Slot == input.ToSlot);
                if (from == null) return "Vật phẩm không còn trong túi.";
                if (!catalog.TryGet(from.ItemId, out var definition)) return "Vật phẩm không xác định.";
                if (to != null && to.ItemId == from.ItemId)
                {
                    int amount = Math.Min(from.Amount, Math.Max(0, definition.MaxStack - to.Amount));
                    if (amount == 0) return "Ô đích đã đầy.";
                    to.Amount += amount;
                    from.Amount -= amount;
                    if (from.Amount == 0) doc.Inventory.Remove(from);
                }
                else
                {
                    from.Slot = input.ToSlot;
                    if (to != null) to.Slot = input.FromSlot;
                }
                return null;
            }));

        app.MapPost("/api/game/inventory/organize", async (HttpRequest request, BackpackRequest input,
            GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => OrganizeInventory(doc, catalog)));

        app.MapPost("/api/game/inventory/discard", async (HttpRequest request, DiscardItemRequest input,
            GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (input.Slot < 0 || input.Slot >= doc.BagSize || string.IsNullOrEmpty(input.ItemId))
                    return "Ô vật phẩm không hợp lệ.";
                var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
                if (stack == null || stack.ItemId != input.ItemId ||
                    !catalog.TryGet(stack.ItemId, out var item) || stack.Amount <= 0 || item.IsTool)
                    return "Vật phẩm không còn nữa.";
                doc.Inventory.Remove(stack);
                // Upgraded trash cans give back 15% of the sell price per level.
                long refund = (long)(item.SellPrice * 0.15 * doc.Progress.TrashCanLevel * stack.Amount);
                if (refund > 0) doc.Money = Math.Min(MoneyLimit, doc.Money + refund);
                return null;
            }));

        app.MapPost("/api/game/craft", async (HttpRequest request, CraftItemRequest input,
            GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => Craft(doc, input.RecipeName, catalog)));
    }

    private static string? Transfer(StateDocument doc, TransferRequest request, IItemCatalog catalog)
    {
        if (!TryChestId(request.SourceChestId, out var sourceChestId) ||
            !TryChestId(request.TargetChestId, out var targetChestId)) return "Mã rương không hợp lệ.";
        if (request.Amount < 1 || request.SourceSlot < 0 || request.SourceSlot >= ChestSize ||
            request.TargetSlot < 0 || request.TargetSlot >= ChestSize ||
            (sourceChestId == null && request.SourceSlot >= doc.BagSize) ||
            (targetChestId == null && request.TargetSlot >= doc.BagSize) ||
            (sourceChestId == targetChestId && request.SourceSlot == request.TargetSlot))
            return "Không chuyển được vật phẩm.";
        var source = FindContainer(doc, sourceChestId);
        var target = FindContainer(doc, targetChestId);
        if (source == null || target == null) return "Không tìm thấy rương.";
        foreach (var chestId in new[] { sourceChestId, targetChestId })
            if (chestId != null && doc.Chests.Find(c => c.Id == chestId) is { } chest &&
                ChestReachError(doc, chest) is string far) return far;
        var from = source.Find(s => s.Slot == request.SourceSlot);
        if (from == null || from.Amount < request.Amount || !catalog.TryGet(from.ItemId, out var definition))
            return "Vật phẩm không có sẵn.";
        var to = target.Find(s => s.Slot == request.TargetSlot);
        if (to != null && (to.ItemId != from.ItemId || to.Amount + request.Amount > definition.MaxStack))
            return "Ô đích không chứa được chồng đồ này.";
        if (to == null && request.Amount > definition.MaxStack) return "Vượt quá số lượng tối đa của một chồng.";
        if (to == null) target.Add(new StackEntry { Slot = request.TargetSlot, ItemId = from.ItemId, Amount = request.Amount });
        else to.Amount += request.Amount;
        from.Amount -= request.Amount;
        if (from.Amount == 0) source.Remove(from);
        return null;
    }

    private static string? OrganizeInventory(StateDocument doc, IItemCatalog catalog)
    {
        var ordered = doc.Inventory.Select(stack => (Stack: stack,
                Item: catalog.TryGet(stack.ItemId, out var item) ? item : null))
            .OrderBy(entry => entry.Item?.IsTool == true ? 0 : 1)
            .ThenBy(entry => entry.Item?.IsTool == true ? "" : entry.Item?.Category, StringComparer.Ordinal)
            .ThenBy(entry => entry.Item?.IsTool == true ? "" : entry.Item?.Name ?? entry.Stack.ItemId,
                StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Stack.Slot);

        var organized = new List<StackEntry>();
        foreach (var (stack, item) in ordered)
        {
            // Keep old save entries even if their catalog definition is gone.
            if (item == null || item.IsTool)
            {
                if (organized.Count >= doc.BagSize) return GameErrors.BagFull;
                organized.Add(new StackEntry { Slot = organized.Count, ItemId = stack.ItemId, Amount = stack.Amount });
                continue;
            }
            if (item.MaxStack < 1 || !CanAdd(organized, stack.ItemId, stack.Amount, item.MaxStack, doc.BagSize))
                return GameErrors.BagFull;
            Add(organized, stack.ItemId, stack.Amount, item.MaxStack, doc.BagSize);
        }
        doc.Inventory = organized;
        return null;
    }

    private static string? Craft(StateDocument doc, string? recipeName, IItemCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(recipeName)) return "Hãy chọn công thức.";
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "CraftingRecipes.json");
        if (!File.Exists(path)) return "Chưa tải được công thức chế tạo.";
        var recipes = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
        if (recipes == null || !recipes.TryGetValue(recipeName, out var recipe))
            return "Không có công thức này.";
        var fields = recipe.Split('/');
        if (fields.Length < 5) return "Công thức bị lỗi.";
        bool learnedFromSkill = SkillRecipeRequirement.TryRead(fields[4], out int skill, out int level) &&
            GameProgression.LevelFromExperience(doc.SkillExperience[skill]) >= level;
        bool robinRecipe = RobinRecipes.Any(recipe => recipe.Name == recipeName);
        if (robinRecipe && !KnowsRobinRecipe(doc.Progress, recipeName)) return "Hãy mua bản vẽ ở cửa hàng Robin.";
        bool learnedAsReward = !robinRecipe && doc.Progress.LearnedShopRecipes.Contains(recipeName);
        if (!robinRecipe && fields[4] != "default" && !learnedFromSkill && !learnedAsReward &&
            (recipeName != "Furnace" || !doc.Progress.Milestones.Seen.Contains("furnace_blueprint")))
            return "Bạn chưa học công thức này.";
        var ingredientTokens = fields[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var outputTokens = fields[2].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (ingredientTokens.Length == 0 || ingredientTokens.Length % 2 != 0 || outputTokens.Length == 0)
            return "Công thức bị lỗi.";
        string outputId = fields[3] == "true" ? "big_craftable_" + outputTokens[0] : RecipeItemId(outputTokens[0]);
        int outputAmount = outputTokens.Length > 1 && int.TryParse(outputTokens[1], out int parsedAmount)
            ? parsedAmount : 1;
        if (outputAmount is < 1 or > 999 || !catalog.TryGet(outputId, out var output))
            return "Không tạo được món của công thức này.";
        var ingredients = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < ingredientTokens.Length; i += 2)
        {
            string token = ingredientTokens[i];
            if (!int.TryParse(ingredientTokens[i + 1], out int count) || count is < 1 or > 999 ||
                !RecipeIngredients.IsCategory(token) && !catalog.TryGet(RecipeItemId(token), out _))
                return "Nguyên liệu của công thức bị lỗi.";
            ingredients[token] = ingredients.GetValueOrDefault(token) + count;
        }
        var proposed = doc.Inventory.Select(s => new StackEntry
            { Slot = s.Slot, ItemId = s.ItemId, Amount = s.Amount }).ToList();
        if (!RecipeIngredients.TryConsume(proposed, ingredients, RecipeItemId))
            return "Không đủ nguyên liệu.";
        if (!CanAdd(proposed, outputId, outputAmount, output.MaxStack, doc.BagSize))
            return GameErrors.BagFull;
        Add(proposed, outputId, outputAmount, output.MaxStack, doc.BagSize);
                doc.Inventory = proposed;
        if (!string.Equals(recipeName, "Wedding Ring", StringComparison.Ordinal))
            doc.Progress.CraftedRecipes.Add(recipeName);
        return null;
    }

    private static string RecipeItemId(string id) =>
        id.StartsWith("(BC)", StringComparison.Ordinal) ? "big_craftable_" + id[4..] : ObjectItemIds.ForIndex(id);

    /// <summary>Inside the farmhouse room: FarmHouse (12 wide), FarmHouse1 (30 wide), FarmHouse2 (levels 2-3).</summary>
    private static bool ValidChestTile(StateDocument doc, string? location, int x, int y) =>
        location == "FarmHouse" && HouseLevel(doc, doc.GameDay) >= 2
            ? x is >= 15 and <= 49 && y is >= 11 and <= 33
            : location == "FarmHouse" && y is >= 2 and <= 10 &&
              x >= 1 && x <= (HouseUpgraded(doc, doc.GameDay) ? 28 : 11);

    // HouseUpgraded, HouseLevel and the upgrade shifts live in HouseCellar.cs.

    private static List<StackEntry>? FindContainer(StateDocument doc, Guid? chestId) => chestId == null
        ? doc.Inventory : doc.Chests.Find(c => c.Id == chestId)?.Slots;

    private static bool TryChestId(string? value, out Guid? id)
    {
        id = null;
        if (string.IsNullOrEmpty(value)) return true;
        if (!Guid.TryParse(value, out var parsed)) return false;
        id = parsed;
        return true;
    }
}
