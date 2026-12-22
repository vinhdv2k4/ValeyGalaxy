using System.Globalization;
using System.Text.Json;

/// <summary>
/// A Data/CraftingRecipes entry as CraftingRecipe reads it: ingredient pairs in their order, what comes out and how
/// the recipe is learned.
/// </summary>
public sealed record CraftingRecipe(string Name, (int Item, int Count)[] Ingredients, string OutputId, int OutputCount,
    string Condition);

public static class CraftingRecipeBook
{
    private static readonly Lazy<CraftingRecipe[]> All = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "CraftingRecipes.json");
        if (!File.Exists(path)) return [];
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new();
        var recipes = new List<CraftingRecipe>();
        foreach (var (name, value) in data)
            if (Read(name, value) is { } recipe) recipes.Add(recipe);
        return recipes.ToArray();
    });

    /// <summary>
    /// The recipes of version 1.5, in file order. The file comes from 1.6: entries naming an item in words
    /// ("BigChest", "Moss", "(BC)13") cannot be read by CraftingRecipe's Convert.ToInt32 and are left out.
    /// </summary>
    public static IReadOnlyList<CraftingRecipe> Every => All.Value;

    public static CraftingRecipe? Find(string? name) => Array.Find(All.Value, recipe => recipe.Name == name);

    internal static CraftingRecipe? Read(string name, string value)
    {
        string[] fields = value.Split('/');
        if (fields.Length < 5 || ReadIngredients(fields[0]) is not { } ingredients) return null;
        string[] output = fields[2].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (output.Length == 0 || !int.TryParse(output[0], NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            return null;
        int count = output.Length > 1 && int.TryParse(output[1], out int amount) ? amount : 1;
        return new CraftingRecipe(name, ingredients,
            fields[3] == "true" ? "big_craftable_" + index.ToString(CultureInfo.InvariantCulture) : ObjectItemIds.ForIndex(index),
            count, fields[4]);
    }

    internal static (int Item, int Count)[]? ReadIngredients(string field)
    {
        string[] tokens = field.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0 || tokens.Length % 2 != 0) return null;
        var ingredients = new (int, int)[tokens.Length / 2];
        for (int i = 0; i < ingredients.Length; i++)
        {
            if (!int.TryParse(tokens[i * 2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int item) ||
                !int.TryParse(tokens[i * 2 + 1], out int count) || count < 1) return null;
            ingredients[i] = (item, count);
        }
        return ingredients;
    }

    /// <summary>CraftingRecipe's constructor: a Trapper (profession 7) makes a Crab Pot from 25 wood and 2 copper bars.</summary>
    public static (int Item, int Count)[] IngredientsFor(CraftingRecipe recipe, IReadOnlySet<int> professions) =>
        recipe.Name == "Crab Pot" && professions.Contains(7) ? [(388, 25), (334, 2)] : recipe.Ingredients;
}

/// <param name="Amount">Clicks in one: 1, 5 (Shift) or 25 (Shift + Ctrl); what cannot be made is left.</param>
/// <param name="Hold">CraftingPage's heldItem: the result stays on the cursor (PlayerProgress.HeldItem).</param>
/// <param name="Station">The Workbench or Cookout Kit in use; null for the menu's page or the kitchen.</param>
/// <param name="Stow">Shift: a result that does not stack goes into the bag at once.</param>
public record CraftItemRequest(Guid RequestId, string? RecipeName, int Amount = 1, bool Hold = false,
    string? Station = null, bool Stow = false);

/// <param name="Action">
/// "click", "take" (right click), "attach" (right click on a rod or slingshot) or "shift" (Shift and click) on bag slot Slot;
/// "equip" on the equipment slot Target (Half: with Shift, straight into the bag); "trash", "drop" or "stow".
/// </param>
public sealed record HeldItemRequest(Guid RequestId, string? Action, int Slot = -1, bool Half = false, string? Target = null);
public sealed record ReadRecipeLetterRequest(Guid RequestId, string? Npc);

/// <summary>The crafting page: recipes known, how many of each were made and the item on the cursor.</summary>
public sealed record CraftingStatus(string[] Known, CollectionCount[] Made, StackEntry? Held);

/// <summary>Crafting (CraftingRecipe.cs, Menus/CraftingPage.cs), the Workbench, the item held on the cursor and recipe letters.</summary>
public static partial class GameStateEndpoints
{
    internal const string WorkbenchId = "big_craftable_208", MiniFridgeId = "big_craftable_216",
        CookoutKitId = "object_926", CookoutFireId = "big_craftable_278";
    /// <summary>A Mini-Fridge's items: a chest with this location and the placed object's id.</summary>
    internal const string MiniFridgeLocation = "MiniFridge";
    private const int QiSeasoning = 917;

    private static void MapCrafting(WebApplication app)
    {
        app.MapPost("/api/game/craft", async (HttpRequest request, CraftItemRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => Craft(doc, input, catalog)));
        app.MapPost("/api/game/held", async (HttpRequest request, HeldItemRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => MoveHeldItem(doc, input, catalog)));
        app.MapPost("/api/game/objects/mini-fridge", async (HttpRequest request, ObjectActionRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => OpenMiniFridge(doc, input)));
        app.MapPost("/api/game/recipe-letter", async (HttpRequest request, ReadRecipeLetterRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ReadRecipeLetter(doc, input.Npc)));
    }

    // ── Known recipes ────────────────────────────────────────────────────────────────────────

    /// <summary>Farmer.craftingRecipes: start, skill level, shops, rewards, letters and Clint's blueprint.</summary>
    private static bool KnowsCraftingRecipe(StateDocument doc, CraftingRecipe recipe) =>
        recipe.Condition == "default" ||
        SkillRecipeRequirement.TryRead(recipe.Condition, out int skill, out int level) && RecipeSkillLevel(doc, skill) >= level ||
        doc.Progress.LearnedShopRecipes.Contains(recipe.Name) || doc.Progress.CraftedRecipes.Contains(recipe.Name) ||
        recipe.Name == "Furnace" && doc.Progress.Milestones.Seen.Contains("furnace_blueprint") ||
        recipe.Name == "Wild Bait" && KnowsWildBait(doc.Progress);

    private static CraftingStatus CraftingStatusFor(StateDocument doc) => new(
        CraftingRecipeBook.Every.Where(recipe => KnowsCraftingRecipe(doc, recipe)).Select(recipe => recipe.Name).ToArray(),
        doc.Progress.CraftCounts.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new CollectionCount(pair.Key, pair.Value)).ToArray(),
        doc.Progress.HeldItem);

    // ── Making ───────────────────────────────────────────────────────────────────────────────

    private static string? Craft(StateDocument doc, CraftItemRequest input, IItemCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(input.RecipeName)) return "Hãy chọn công thức.";
        var recipe = CraftingRecipeBook.Find(input.RecipeName);
        if (recipe == null) return "Không có công thức này.";
        if (!KnowsCraftingRecipe(doc, recipe))
            return RobinRecipes.Any(entry => entry.Name == recipe.Name) ? "Hãy mua bản vẽ ở cửa hàng Robin."
                : "Bạn chưa học công thức này.";
        var containers = new List<List<StackEntry>>();
        if (!string.IsNullOrEmpty(input.Station))
        {
            var bench = FindPlaced(doc, input.Station);
            if (bench == null || bench.ItemId != WorkbenchId) return "Không tìm thấy bàn chế tạo.";
            if (!NearObject(doc, bench.Location, bench.X, bench.Y)) return "Hãy lại gần bàn chế tạo.";
            containers = WorkbenchContainers(doc, bench);
        }
        return Make(doc, catalog, CraftingRecipeBook.IngredientsFor(recipe, doc.Progress.Professions), recipe.OutputId,
            recipe.OutputCount, containers, false, input.Amount, input.Hold, input.Stow, () =>
            {
                doc.Progress.CraftCounts[recipe.Name] = doc.Progress.CraftCounts.GetValueOrDefault(recipe.Name) + recipe.OutputCount;
                doc.Progress.CraftedRecipes.Add(recipe.Name);
            });
    }

    /// <summary>
    /// CraftingPage.clickCraftingRecipe, once for each click a Shift click stands for. The result goes onto the
    /// cursor (onto what is there only when it stacks), or into the bag for a request that does not hold it. A dish
    /// with Qi Seasoning at hand uses one and comes out in gold quality.
    /// </summary>
    private static string? Make(StateDocument doc, IItemCatalog catalog, (int Item, int Count)[] ingredients, string outputId,
        int outputCount, List<List<StackEntry>> containers, bool cooking, int amount, bool hold, bool stow, Action made)
    {
        if (amount is not (1 or 5 or 25)) return "Số lượng không hợp lệ.";
        if (!catalog.TryGet(outputId, out var plain)) return "Không tạo được món của công thức này.";
        for (int i = 0; i < amount; i++)
        {
            if (!RecipeIngredients.Has(doc.Inventory, containers, ingredients)) return i == 0 ? "Không đủ nguyên liệu." : null;
            var output = plain;
            (int, int)[] seasoning = [(QiSeasoning, 1)];
            bool seasoned = cooking && RecipeIngredients.Has(doc.Inventory, containers, seasoning) &&
                            catalog.TryGet(WithQuality(outputId, 2), out output);
            output ??= plain;
            int max = Math.Max(1, output.MaxStack);
            var held = doc.Progress.HeldItem;
            if (hold && held != null && (held.ItemId != output.Id || held.Amount + outputCount - 1 >= max))
                return i == 0 ? "Hãy đặt món đang cầm xuống trước." : null;
            var bag = doc.Inventory;
            var before = bag.Select(stack => new StackEntry { Slot = stack.Slot, ItemId = stack.ItemId, Amount = stack.Amount }).ToList();
            var storesBefore = hold ? null : containers.Select(slots => slots.Select(stack => new StackEntry
                { Slot = stack.Slot, ItemId = stack.ItemId, Amount = stack.Amount }).ToList()).ToList();
            if (!RecipeIngredients.Consume(bag, containers, ingredients)) return "Không đủ nguyên liệu.";
            if (seasoned && !RecipeIngredients.Consume(bag, containers, seasoning)) return "Không đủ nguyên liệu.";
            if (hold)
            {
                if (held == null) doc.Progress.HeldItem = new StackEntry { Slot = -1, ItemId = output.Id, Amount = outputCount };
                else held.Amount += outputCount;
            }
            else if (CanAdd(bag, output.Id, outputCount, max, doc.BagSize))
                Add(bag, output.Id, outputCount, max, doc.BagSize);
            else
            {
                if (i == 0) return GameErrors.BagFull;
                doc.Inventory = before;
                for (int c = 0; c < containers.Count; c++)
                {
                    containers[c].Clear();
                    containers[c].AddRange(storesBefore![c]);
                }
                return null;
            }
            made();
        }
        if (stow && doc.Progress.HeldItem is { } single && catalog.TryGet(single.ItemId, out var tool) && tool.MaxStack <= 1 &&
            CanAdd(doc.Inventory, single.ItemId, single.Amount, 1, doc.BagSize))
        {
            Add(doc.Inventory, single.ItemId, single.Amount, 1, doc.BagSize);
            doc.Progress.HeldItem = null;
        }
        return null;
    }

    /// <summary>
    /// Workbench.checkForAction: the chests on the eight tiles around it, in its order; the kitchen's fridge and
    /// Mini-Fridges count too, the Auto-Grabber, the Mill and Junimo huts do not.
    /// </summary>
    private static List<List<StackEntry>> WorkbenchContainers(StateDocument doc, PlacedObject bench)
    {
        (int X, int Y)[] around = [(-1, 1), (0, 1), (1, 1), (-1, 0), (1, 0), (-1, -1), (0, -1), (1, -1)];
        var containers = new List<List<StackEntry>>();
        foreach (var (dx, dy) in around)
        {
            int x = bench.X + dx, y = bench.Y + dy;
            if (bench.Location == "FarmHouse" && FridgeTile(doc) == (x, y))
            {
                if (EnsureFridge(doc) is { } fridge) containers.Add(fridge.Slots);
                continue;
            }
            if (doc.Chests.Find(chest => chest.Location == bench.Location && chest.TileX == x && chest.TileY + 1 == y) is { } box)
                containers.Add(box.Slots);
            else if (doc.Progress.PlacedObjects.Find(item => item.ItemId == MiniFridgeId && item.Location == bench.Location &&
                         item.X == x && item.Y == y) is { } mini)
                containers.Add(MiniFridgeChest(doc, mini).Slots);
        }
        return containers;
    }

    /// <summary>The fridge's tile (Buildings 173) on our FarmHouse1 and FarmHouse2 maps, or null without a kitchen.</summary>
    private static (int X, int Y)? FridgeTile(StateDocument doc) => HouseLevel(doc, doc.GameDay) switch
    {
        0 => null,
        1 => (6, 4),
        _ => (24, 23)
    };

    // ── Mini-Fridge and Cookout Kit ──────────────────────────────────────────────────────────

    private static ChestEntry MiniFridgeChest(StateDocument doc, PlacedObject placed)
    {
        var chest = doc.Chests.Find(entry => entry.Id == placed.Id);
        if (chest != null) return chest;
        chest = new ChestEntry
            { Id = placed.Id, Name = "Tủ lạnh mini", Location = MiniFridgeLocation, TileX = placed.X, TileY = placed.Y };
        doc.Chests.Add(chest);
        return chest;
    }

    /// <summary>Chest.checkForAction of a Mini-Fridge: its 36 slots in the chest menu.</summary>
    private static string? OpenMiniFridge(StateDocument doc, ObjectActionRequest input)
    {
        var placed = FindPlaced(doc, input.ObjectId);
        if (placed == null || placed.ItemId != MiniFridgeId) return "Không tìm thấy tủ lạnh mini.";
        if (!NearObject(doc, placed.Location, placed.X, placed.Y)) return "Hãy lại gần tủ lạnh.";
        MiniFridgeChest(doc, placed);
        return null;
    }

    /// <summary>Object.placementAction case 216: a farmhouse with a kitchen only (MiniFridge_NoKitchen).</summary>
    private static string? MiniFridgePlaceError(StateDocument doc, string itemId, string location) =>
        itemId != MiniFridgeId ? null : location != "FarmHouse" ? "Không thể đặt đồ ở đây."
            : !HouseUpgraded(doc, doc.GameDay) ? "Chỉ đặt được tủ lạnh mini trong nhà có bếp." : null;

    /// <summary>Chest.performToolAction: a Mini-Fridge with items in it stays where it is.</summary>
    private static string? MiniFridgePickUpError(StateDocument doc, PlacedObject placed)
    {
        if (placed.ItemId != MiniFridgeId) return null;
        if (doc.Chests.Any(chest => chest.Id == placed.Id && chest.Slots.Count > 0)) return "Hãy lấy hết đồ trong tủ lạnh trước.";
        doc.Chests.RemoveAll(chest => chest.Id == placed.Id);
        return null;
    }

    /// <summary>Torch.destroyOvernight: a Cookout Kit's fire is gone in the morning.</summary>
    private static void CookoutMorning(StateDocument doc) =>
        doc.Progress.PlacedObjects.RemoveAll(placed => placed.ItemId == CookoutFireId);

    // ── The item on the cursor ───────────────────────────────────────────────────────────────

    private static string? MoveHeldItem(StateDocument doc, HeldItemRequest input, IItemCatalog catalog)
    {
        var held = doc.Progress.HeldItem;
        switch (input.Action)
        {
            case "click":
            case "take":
            case "attach":
            case "shift":
                if (input.Slot < 0 || input.Slot >= doc.BagSize) return "Ô túi đồ không hợp lệ.";
                var there = doc.Inventory.Find(stack => stack.Slot == input.Slot);
                return input.Action switch
                {
                    "click" => ClickBagSlot(doc, there, input.Slot, catalog),
                    "take" => TakeFromBagSlot(doc, there, input.Half, catalog),
                    "attach" => AttachHeld(doc, there, catalog),
                    _ => ShiftClickSlot(doc, there, input.Slot, catalog)
                };
            case "equip":
                return EquipHeld(doc, input.Target, input.Half);
            case "trash":
            case "drop":
                if (held == null) return "Bạn không cầm vật phẩm nào.";
                if (!catalog.TryGet(held.ItemId, out var item) || !CanBeTrashed(item) ||
                    input.Action == "drop" && item.Category == "Weapon") return "Không thể bỏ vật phẩm này.";
                if (input.Action == "trash")
                {
                    long refund = TrashRefund(doc, held, catalog);
                    if (refund > 0) doc.Money = Math.Min(MoneyLimit, doc.Money + refund);
                }
                else if (!DropHeldItem(doc, held)) return "Không thể thả đồ ở đây.";
                doc.Progress.HeldItem = null;
                return null;
            case "stow":
                StowHeldItem(doc, catalog);
                return null;
            default:
                return "Thao tác không hợp lệ.";
        }
    }

    /// <summary>InventoryMenu.leftClick with heldItem: pick the stack up, put it down, stack it or swap.</summary>
    private static string? ClickBagSlot(StateDocument doc, StackEntry? there, int slot, IItemCatalog catalog)
    {
        var held = doc.Progress.HeldItem;
        if (held == null)
        {
            if (there == null) return "Ô này đang trống.";
            doc.Inventory.Remove(there);
            there.Slot = -1;
            doc.Progress.HeldItem = there;
            return null;
        }
        int max = catalog.TryGet(held.ItemId, out var item) ? Math.Max(1, item.MaxStack) : held.Amount;
        if (there != null && there.ItemId == held.ItemId && max > 1)
        {
            int put = Math.Min(held.Amount, Math.Max(0, max - there.Amount));
            there.Amount += put;
            held.Amount -= put;
            if (held.Amount == 0) doc.Progress.HeldItem = null;
            return null;
        }
        if (there != null)
        {
            doc.Inventory.Remove(there);
            there.Slot = -1;
        }
        doc.Progress.HeldItem = there;
        held.Slot = slot;
        doc.Inventory.Add(held);
        return null;
    }

    /// <summary>InventoryMenu.rightClick: one item, or with Shift half the stack (rounded up), onto the cursor.</summary>
    private static string? TakeFromBagSlot(StateDocument doc, StackEntry? there, bool half, IItemCatalog catalog)
    {
        if (there == null) return "Ô này đang trống.";
        var held = doc.Progress.HeldItem;
        int amount = half ? (there.Amount + 1) / 2 : 1;
        if (held != null)
        {
            int max = catalog.TryGet(held.ItemId, out var item) ? Math.Max(1, item.MaxStack) : held.Amount;
            amount = Math.Min(amount, max - held.Amount);
            if (held.ItemId != there.ItemId || amount < 1) return "Hãy đặt món đang cầm xuống trước.";
            held.Amount += amount;
        }
        else doc.Progress.HeldItem = new StackEntry { Slot = -1, ItemId = there.ItemId, Amount = amount };
        there.Amount -= amount;
        if (there.Amount == 0) doc.Inventory.Remove(there);
        return null;
    }

    /// <summary>
    /// IClickableMenu.emergencyShutDown: Utility.CollectOrDrop puts the held item into the bag, what does not fit on the
    /// ground. Off the map (or a tool) it stays held until there is room.
    /// </summary>
    private static void StowHeldItem(StateDocument doc, IItemCatalog catalog)
    {
        // The bundle page's slot being filled is emptied with it (JunimoNoteMenu.emergencyShutDown).
        ReturnPartialDonation(doc, catalog, toHand: false);
        if (doc.Progress.HeldItem is not { } held) return;
        bool known = catalog.TryGet(held.ItemId, out var item);
        int max = known ? Math.Max(1, item!.MaxStack) : held.Amount;
        while (held.Amount > 0 && CanAdd(doc.Inventory, held.ItemId, 1, max, doc.BagSize))
        {
            Add(doc.Inventory, held.ItemId, 1, max, doc.BagSize);
            held.Amount--;
        }
        if (held.Amount == 0 || known && !item!.IsTool && DropHeldItem(doc, held)) doc.Progress.HeldItem = null;
    }

    private static bool DropHeldItem(StateDocument doc, StackEntry held)
    {
        if (WorldSessionEndpoints.LocationOf(doc.UserId) is not { } location ||
            !WorldSessionEndpoints.TryGetPlayerTile(doc.UserId, location, out int x, out int y)) return false;
        Drop(doc, location, x, y + 1, held.ItemId, held.Amount, held.Amount);
        return true;
    }

    /// <summary>
    /// Utility.getTrashReclamationPrice: 15% a trash can level of what the stack sells for; craftables and
    /// furniture give nothing back.
    /// </summary>
    private static long TrashRefund(StateDocument doc, StackEntry stack, IItemCatalog catalog)
    {
        if (!catalog.TryGet(stack.ItemId, out var item) ||
            stack.ItemId.StartsWith("big_craftable_", StringComparison.Ordinal) ||
            stack.ItemId.StartsWith("furniture_", StringComparison.Ordinal)) return 0;
        int price = ShippingRules.IndexOf(stack.ItemId) >= 0 ? SalePrice(doc, item, catalog) : item.SellPrice;
        return (long)(stack.Amount * (price * (double)(0.15f * doc.Progress.TrashCanLevel)));
    }

    // ── Recipe letters ───────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Stats.checkForFriendshipAchievements: a villager close enough for a recipe the farmer lacks mails it for the
    /// next morning, one letter each at a time (Game1.newDay takes "NameCooking" out of mailReceived, so the next recipe
    /// comes after a day without one). Krobus mails the Dark Sign the same way ("KrobusCrafting").
    /// </summary>
    private static void RecipeLettersMorning(StateDocument doc, int endedDay)
    {
        var letters = CookingOf(doc).RecipeLetters;
        foreach (var npc in CookingRecipeBook.Friends)
        {
            if (letters.TryGetValue(npc, out int read) && (read == 0 || read == endedDay)) continue;
            letters.Remove(npc);
            if (NextFriendRecipe(doc, npc, true) != null) letters[npc] = 0;
        }
        if (!letters.ContainsKey(KrobusLetter) && doc.Progress.FriendshipPoints.GetValueOrDefault("Krobus") >= 750 &&
            CraftingRecipeBook.Find(DarkSignRecipe) is { } sign && !KnowsCraftingRecipe(doc, sign)) letters[KrobusLetter] = 0;
    }

    private const string KrobusLetter = "KrobusCrafting", DarkSignRecipe = "Dark Sign";

    /// <summary>LetterViewerMenu: of the villager's unknown recipes, the one for the fewest hearts (the later of equals).</summary>
    private static string? NextFriendRecipe(StateDocument doc, string npc, bool close)
    {
        var known = KnownCookingRecipes(doc);
        int points = doc.Progress.FriendshipPoints.GetValueOrDefault(npc);
        return CookingRecipeBook.FriendRecipes(npc).Where(entry => !known.Contains(entry.Recipe) && (!close || points >= entry.Hearts * 250))
            .OrderByDescending(entry => entry.Hearts).Select(entry => entry.Recipe).LastOrDefault();
    }

    private static string? ReadRecipeLetter(StateDocument doc, string? npc)
    {
        var letters = CookingOf(doc).RecipeLetters;
        if (npc == null || !letters.TryGetValue(npc, out int read) || read != 0) return "Không có thư.";
        letters[npc] = doc.GameDay;
        if (npc == KrobusLetter) doc.Progress.LearnedShopRecipes.Add(DarkSignRecipe);
        else if (NextFriendRecipe(doc, npc, false) is string recipe) CookingOf(doc).LearnedRecipes.Add(recipe);
        return null;
    }
}
