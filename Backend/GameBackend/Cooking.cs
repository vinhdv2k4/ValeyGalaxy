/// <summary>Farmer.cookingRecipes learned outside CookingRecipeBook's rules, and Farmer.recipesCooked.</summary>
public sealed class CookingState
{
    /// <summary>Recipes learned on TV, from letters and in shops, by Data/CookingRecipes key. Never forgotten.</summary>
    public HashSet<string> LearnedRecipes { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Farmer.recipesCooked: dish object index to times cooked.</summary>
    public Dictionary<int, int> Cooked { get; set; } = new();
    /// <summary>FarmerTeam.lastDayQueenOfSauceRerunUpdated / queenOfSauceRerunWeek.</summary>
    public int RerunDay { get; set; }
    public int RerunWeek { get; set; }
    /// <summary>
    /// Villagers' recipe letters ("Emily", or "KrobusCrafting"): 0 waits in the mailbox, else the day it was read.
    /// </summary>
    public Dictionary<string, int> RecipeLetters { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Saves from before the letters have learned what their hearts already gave.</summary>
    public bool HeartsLearned { get; set; }
}

/// <param name="Station">The Cookout Kit's fire, or null for the farmhouse kitchen. The rest as CraftItemRequest.</param>
public sealed record CookRequest(Guid RequestId, string? RecipeName, int Amount = 1, bool Hold = false,
    string? Station = null);
public sealed record CookingRequest(Guid RequestId);

/// <summary>What the kitchen shows: known recipes, dishes cooked, the fridge and today's TV episode.</summary>
public sealed record CookingStatus(string[] Known, CollectionCount[] Cooked, string? FridgeId, string? TvRecipe,
    string[] Letters);

/// <summary>
/// The farmhouse kitchen (FarmHouse.performAction "kitchen" → GameLocation.ActivateKitchen →
/// CraftingPage(cooking: true)), its fridge (FarmHouse.fridge, a Chest) and The Queen of Sauce
/// (TV.getWeeklyRecipe), which teaches the recipe of the week.
/// </summary>
public static partial class GameStateEndpoints
{
    /// <summary>The fridge is kept as a chest with this location, so the chest menu endpoints work on it.</summary>
    internal const string FridgeLocation = "Fridge";

    /// <summary>Data/TV/CookingChannel (1.5): the recipe shown each week, weeks 1-32 (Spring 7, year 1 is week 1).</summary>
    private static readonly string[] QueenOfSauceWeeks =
    {
        "", "Stir Fry", "Coleslaw", "Radish Salad", "Omelet", "Baked Fish", "Pancakes", "Maki Roll", "Bread",
        "Tortilla", "Trout Soup", "Glazed Yams", "Artichoke Dip", "Plum Pudding", "Chocolate Cake", "Pumpkin Pie",
        "Cranberry Candy", "Pizza", "Hashbrowns", "Complete Breakfast", "Lucky Lunch", "Carp Surprise", "Maple Bar",
        "Pink Cake", "Roasted Hazelnuts", "Fruit Salad", "Blackberry Cobbler", "Crab Cakes", "Fiddlehead Risotto",
        "Poppyseed Muffin", "Lobster Bisque", "Bruschetta", "Shrimp Cocktail"
    };

    private static void MapCooking(WebApplication app)
    {
        app.MapPost("/api/game/cook", async (HttpRequest request, CookRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => Cook(doc, input, catalog)));
        app.MapPost("/api/game/fridge", async (HttpRequest request, CookingRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
                HouseUpgraded(doc, doc.GameDay) ? EnsureFridge(doc) == null ? "Không mở được tủ lạnh." : null
                    : "Nhà chưa có bếp."));
        app.MapPost("/api/game/cooking/queen-of-sauce", async (HttpRequest request, CookingRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, WatchQueenOfSauce));
    }

    private static CookingState CookingOf(StateDocument doc) => doc.Progress.Cooking ??= new();

    private static ChestEntry? EnsureFridge(StateDocument doc)
    {
        var fridge = doc.Chests.Find(chest => chest.Location == FridgeLocation);
        if (fridge != null) return fridge;
        fridge = new ChestEntry { Id = Guid.NewGuid(), Name = "Tủ lạnh", Location = FridgeLocation };
        doc.Chests.Add(fridge);
        return fridge;
    }

    /// <summary>Farmer.cookingRecipes: Fried Egg, skill recipes and the ones learned from TV, letters and shops.</summary>
    private static HashSet<string> KnownCookingRecipes(StateDocument doc)
    {
        LearnHeartRecipes(doc);
        var known = CookingRecipeBook.Known(skill => RecipeSkillLevel(doc, skill), _ => -1)
            .Select(recipe => recipe.Name).ToHashSet(StringComparer.Ordinal);
        known.UnionWith(CookingOf(doc).LearnedRecipes);
        return known;
    }

    /// <summary>Once for each save: the recipes its friendships gave before they came by letter.</summary>
    private static void LearnHeartRecipes(StateDocument doc)
    {
        var cooking = CookingOf(doc);
        if (cooking.HeartsLearned) return;
        cooking.HeartsLearned = true;
        cooking.LearnedRecipes.UnionWith(CookingRecipeBook.Friends.SelectMany(npc => CookingRecipeBook.FriendRecipes(npc)
            .Where(entry => doc.Progress.FriendshipPoints.GetValueOrDefault(npc) >= entry.Hearts * 250)
            .Select(entry => entry.Recipe)));
    }

    private static CookingStatus CookingStatusFor(StateDocument doc) => new(
        KnownCookingRecipes(doc).Order(StringComparer.Ordinal).ToArray(),
        CookingOf(doc).Cooked.OrderBy(pair => pair.Key)
            .Select(pair => new CollectionCount(pair.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), pair.Value))
            .ToArray(),
        doc.Chests.Find(chest => chest.Location == FridgeLocation)?.Id.ToString(),
        QueenOfSauceRecipe(doc),
        CookingOf(doc).RecipeLetters.Where(pair => pair.Value == 0).Select(pair => pair.Key).Order(StringComparer.Ordinal).ToArray());

    /// <summary>
    /// TV.getWeeklyRecipe: Sundays show week DaysPlayed % 224 / 7 (week 32 on day 224); Wednesdays after
    /// the first week rerun a past week the farmer has not learned yet (TV.getRerunWeek), picked once a day.
    /// </summary>
    private static string? QueenOfSauceRecipe(StateDocument doc)
    {
        int day = doc.GameDay;
        if (day < 1) return null;
        if (day % 7 == 0)
        {
            int week = day % 224 == 0 ? 32 : day % 224 / 7;
            return QueenOfSauceWeeks[week];
        }
        if (day % 7 != 3 || day <= 7) return null;
        var cooking = CookingOf(doc);
        if (cooking.RerunDay == day && cooking.RerunWeek is >= 1 and <= 32) return QueenOfSauceWeeks[cooking.RerunWeek];
        return QueenOfSauceWeeks[RerunWeek(doc, day)];
    }

    private static int RerunWeek(StateDocument doc, int day)
    {
        int maximum = Math.Clamp((day - 3) / 7, 1, 32);
        var known = KnownCookingRecipes(doc);
        var unlearned = Enumerable.Range(1, maximum).Where(week => !known.Contains(QueenOfSauceWeeks[week])).ToList();
        var random = new Random(day + QuestJournal.SeedFor(doc.UserId) / 2);
        return unlearned.Count != 0 ? unlearned[random.Next(unlearned.Count)] : Math.Max(1, 1 + random.Next(maximum));
    }

    private static string? WatchQueenOfSauce(StateDocument doc)
    {
        string? recipe = QueenOfSauceRecipe(doc);
        if (recipe == null) return "Hôm nay không có chương trình Nữ hoàng nước sốt.";
        var cooking = CookingOf(doc);
        if (doc.GameDay % 7 == 3 && cooking.RerunDay != doc.GameDay)
        {
            cooking.RerunDay = doc.GameDay;
            cooking.RerunWeek = Array.IndexOf(QueenOfSauceWeeks, recipe);
        }
        cooking.LearnedRecipes.Add(recipe);
        return null;
    }

    /// <summary>
    /// CraftingPage.clickCraftingRecipe (cooking): in the kitchen with the fridge and then every Mini-Fridge of the
    /// farmhouse (GameLocation.ActivateKitchen), or at a Cookout Kit with the backpack alone (Torch.checkForAction).
    /// </summary>
    private static string? Cook(StateDocument doc, CookRequest input, IItemCatalog catalog)
    {
        var containers = new List<List<StackEntry>>();
        if (!string.IsNullOrEmpty(input.Station))
        {
            var fire = FindPlaced(doc, input.Station);
            if (fire == null || fire.ItemId != CookoutFireId) return "Không tìm thấy bếp dã ngoại.";
            if (!NearObject(doc, fire.Location, fire.X, fire.Y)) return "Hãy lại gần bếp.";
        }
        else
        {
            if (!HouseUpgraded(doc, doc.GameDay)) return "Nhà chưa có bếp.";
            if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, "FarmHouse")) return "Hãy vào bếp trong nhà.";
            if (EnsureFridge(doc) is { } fridge) containers.Add(fridge.Slots);
            foreach (var placed in doc.Progress.PlacedObjects.Where(placed => placed.Location == "FarmHouse" && placed.ItemId == MiniFridgeId).ToList())
                containers.Add(MiniFridgeChest(doc, placed).Slots);
        }
        var recipe = CookingRecipeBook.Every.FirstOrDefault(entry => entry.Name == input.RecipeName);
        if (recipe == null) return "Không có công thức này.";
        if (!KnownCookingRecipes(doc).Contains(recipe.Name)) return "Bạn chưa biết công thức này.";
        var ingredients = new (int, int)[recipe.IngredientFields.Length / 2];
        for (int i = 0; i < ingredients.Length; i++)
        {
            ingredients[i] = (recipe.IngredientFields[i * 2], recipe.IngredientFields[i * 2 + 1]);
            if (ingredients[i].Item1 == 0 || ingredients[i].Item2 < 1) return "Công thức không hợp lệ.";
        }
        var cooking = CookingOf(doc);
        string? error = Make(doc, catalog, ingredients, ObjectItemIds.ForIndex(recipe.Output), 1, containers, true,
            input.Amount, input.Hold, false, () => cooking.Cooked[recipe.Output] = cooking.Cooked.GetValueOrDefault(recipe.Output) + 1);
        if (error != null) return error;
        // Stats.checkForCookingAchievements: 10 and 25 dishes of known recipes, then every recipe.
        var known = KnownCookingRecipes(doc);
        int cooked = CookingRecipeBook.Every.Count(entry => known.Contains(entry.Name) && cooking.Cooked.ContainsKey(entry.Output));
        if (cooked >= 10) doc.Progress.Achievements.Add(15);
        if (cooked >= 25) doc.Progress.Achievements.Add(16);
        if (cooked >= CookingRecipeBook.Every.Count) doc.Progress.Achievements.Add(17);
        return null;
    }
}
