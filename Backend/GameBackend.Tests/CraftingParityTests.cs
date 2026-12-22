using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Module 17 of the parity audit: CraftingRecipe.cs, CraftingPage.cs and where recipes are learned.</summary>
[Collection("Database")]
public sealed class CraftingParityTests
{
    private sealed class World : IDisposable
    {
        public required string Directory;
        public required Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory;
        public required HttpClient Client;
        public required Guid UserId;

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
            try { System.IO.Directory.Delete(Directory, true); } catch (IOException) { }
        }

        public async Task Edit(Action<PlayerState, PlayerProgress> change)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync(s => s.UserId == UserId);
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            change(state, progress);
            state.ProgressJson = JsonSerializer.Serialize(progress);
            await db.SaveChangesAsync();
        }

        public Task Bag(params (string Id, int Amount)[] items) => Edit((state, _) => state.InventoryJson =
            JsonSerializer.Serialize(items.Select((item, slot) => new StackEntry { Slot = slot, ItemId = item.Id, Amount = item.Amount })
                .Where(stack => stack.Amount > 0).ToList()));

        public async Task StandAt(string location, int x, int y) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync",
                new { location, x = x + 0.5f, y = 0.5f - y, facingX = 0, facingY = -1 })).EnsureSuccessStatusCode();

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        public async Task<GameSnapshot> Ok(string path, object body)
        {
            using var response = await Client.PostAsJsonAsync("/api/game/" + path, body);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
        }

        public async Task Refused(string path, object body)
        {
            using var response = await Client.PostAsJsonAsync("/api/game/" + path, body);
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        }

        public Task<GameSnapshot> Held(string action, int slot = -1, bool half = false) =>
            Ok("held", new HeldItemRequest(Guid.NewGuid(), action, slot, half));

        public async Task<GameSnapshot> NextDay() => await Ok("day/advance",
            new AdvanceDayRequest(Guid.NewGuid(), (await State()).GameDay + 1));
    }

    private static CraftItemRequest Make(string recipe, int amount = 1, bool hold = true, string? station = null, bool stow = false) =>
        new(Guid.NewGuid(), recipe, amount, hold, station, stow);

    private static async Task<World> Start(string name, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-crafting-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "crafting.db"),
            "CraftingParityTestsSecret_2026_LongEnoughToSign");
        var client = factory.CreateClient();
        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
        registration.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        Guid userId;
        using (var scope = factory.Services.CreateScope())
            userId = (await scope.ServiceProvider.GetRequiredService<GameDb>().Users.SingleAsync(u => u.Username == name)).Id;
        var world = new World { Directory = directory, Factory = factory, Client = client, UserId = userId };
        await world.Edit((state, _) => state.BagSize = 36);
        await world.Bag(items);
        return world;
    }

    private static int Amount(GameSnapshot state, string id) => state.Inventory.Where(s => s.ItemId == id).Sum(s => s.Amount);

    [Fact]
    public void RecipesOfVersion16AreLeftOut()
    {
        Assert.Null(CraftingRecipeBook.Find("Big Chest"));
        Assert.Null(CraftingRecipeBook.Find("Heavy Furnace"));
        Assert.Null(CraftingRecipeBook.Find("Tent Kit"));
        Assert.DoesNotContain(CookingRecipeBook.Every, recipe => recipe.Name == "Moss Soup");
        Assert.Equal("s Foraging 9", CraftingRecipeBook.Find("Cookout Kit")!.Condition);
        Assert.Equal([(388, 25), (334, 2)], CraftingRecipeBook.IngredientsFor(CraftingRecipeBook.Find("Crab Pot")!, new HashSet<int> { 7 }));
        Assert.Equal(("object_839", 1), (CraftingRecipeBook.Find("Thorns Ring")!.OutputId, CraftingRecipeBook.Find("Thorns Ring")!.OutputCount));
    }

    [Theory]
    [InlineData(-4, "fish_145", true)]
    [InlineData(-4, "object_715", true)]   // Lobster
    [InlineData(-4, "fish_153", false)]    // Green Algae
    [InlineData(-5, "object_289", true)]   // Ostrich Egg
    [InlineData(-5, "object_107", false)]  // Dinosaur Egg
    [InlineData(-6, "object_186@2", true)]
    [InlineData(-777, "object_497", true)]
    [InlineData(388, "wood", true)]
    [InlineData(13, "big_craftable_13", false)]
    public void IngredientsGoByIndexAndCategory(int ingredient, string itemId, bool matches) =>
        Assert.Equal(matches, RecipeIngredients.Matches(ingredient, itemId));

    [Fact]
    public void TheLastStackGoesFirstAndContainersCloseTheGap()
    {
        var bag = new List<StackEntry>
        {
            new() { Slot = 0, ItemId = "object_176", Amount = 2 }, new() { Slot = 4, ItemId = "object_176@4", Amount = 1 }
        };
        var fridge = new List<StackEntry>
        {
            new() { Slot = 0, ItemId = "object_186", Amount = 1 }, new() { Slot = 1, ItemId = "object_184", Amount = 1 },
            new() { Slot = 5, ItemId = "object_24", Amount = 1 }
        };
        Assert.True(RecipeIngredients.Consume(bag, [fridge], [(-5, 2), (-6, 1)]));
        var egg = Assert.Single(bag);
        Assert.Equal((0, 1), (egg.Slot, egg.Amount));
        Assert.Equal(["object_186", "object_24"], fridge.OrderBy(s => s.Slot).Select(s => s.ItemId));
        Assert.Equal([0, 1], fridge.Select(s => s.Slot).Order());
        Assert.False(RecipeIngredients.Consume(bag, [fridge], [(-6, 2)]));
    }

    [Fact]
    public async Task CraftingHoldsTheResultOnTheCursor()
    {
        using var world = await Start("crafthold", ("wood", 30), ("stone", 3));
        // Torch is not here: Wood Path is one wood for one path. Five at a time with Shift.
        var state = await world.Ok("craft", Make("Wood Path", 5));
        Assert.Equal(5, state.Crafting!.Held!.Amount);
        Assert.Equal(25, Amount(state, "wood"));
        Assert.Equal(5, state.Crafting.Made.Single(entry => entry.ItemId == "Wood Path").Amount);
        // What is on the cursor must stack with the result.
        await world.Refused("craft", Make("Cobblestone Path"));
        // 25 asked, 25 wood left: all of it.
        state = await world.Ok("craft", Make("Wood Path", 25));
        Assert.Equal(30, state.Crafting!.Held!.Amount);
        Assert.Equal(0, Amount(state, "wood"));
        await world.Refused("craft", Make("Wood Path"));

        // Put down, half taken back, swapped with the stones.
        state = await world.Held("click", 10);
        Assert.Null(state.Crafting!.Held);
        Assert.Equal(30, state.Inventory.Single(s => s.Slot == 10).Amount);
        state = await world.Held("take", 10, half: true);
        Assert.Equal(15, state.Crafting!.Held!.Amount);
        state = await world.Held("click", 1);
        Assert.Equal("stone", state.Crafting!.Held!.ItemId);
        Assert.Equal(15, state.Inventory.Single(s => s.Slot == 1).Amount);
        // Closing the menu gives it back; nothing is lost.
        state = await world.Held("stow");
        Assert.Null(state.Crafting!.Held);
        Assert.Equal(3, Amount(state, "stone"));
        Assert.Equal(30, state.Inventory.Where(s => s.Slot is 1 or 10).Sum(s => s.Amount));
    }

    [Fact]
    public async Task RetriedRequestCraftsOnceAndAFullBagRefuses()
    {
        using var world = await Start("craftretry", ("wood", 10));
        var request = Make("Wood Path", hold: false);
        await world.Ok("craft", request);
        var state = await world.Ok("craft", request);
        Assert.Equal(9, Amount(state, "wood"));
        await world.Refused("craft", Make("Wood Path", 7));
        await world.Refused("craft", Make("Keg"));
        await world.Edit((s, _) =>
        {
            s.BagSize = 12;
            s.InventoryJson = JsonSerializer.Serialize(Enumerable.Range(0, 12).Select(slot =>
                new StackEntry { Slot = slot, ItemId = slot == 0 ? "wood" : "stone", Amount = 5 }).ToList());
        });
        await world.Refused("craft", Make("Wood Path", hold: false));
        Assert.Equal(5, Amount(await world.State(), "wood"));
    }

    [Fact]
    public async Task TrashingAHeldStackPaysTheCansShare()
    {
        using var world = await Start("crafttrash", ("object_787", 2), ("axe", 1));
        await world.Edit((_, progress) => progress.TrashCanLevel = 2);
        long money = (await world.State()).Money;
        await world.Held("click", 0);
        var state = await world.Held("trash");
        Assert.Null(state.Crafting!.Held);
        Assert.Equal(money + 300, state.Money);
        await world.Held("click", 1);
        await world.Refused("held", new HeldItemRequest(Guid.NewGuid(), "trash"));
        // The night puts a forgotten item back.
        state = await world.NextDay();
        Assert.Null(state.Crafting!.Held);
        Assert.Equal(1, Amount(state, "axe"));
    }

    [Fact]
    public async Task SeasoningMakesGoldDishesAndMiniFridgesCount()
    {
        using var world = await Start("craftseason", ("object_917", 1), ("big_craftable_216", 1));
        await world.StandAt("FarmHouse", 10, 8);
        var place = new PlaceObjectRequest(Guid.NewGuid(), "big_craftable_216", "FarmHouse", 10, 8);
        await world.Refused("objects/place", place);
        await world.Edit((_, progress) => progress.HouseLevelBase = 1);
        var state = await world.Ok("objects/place", place with { RequestId = Guid.NewGuid() });
        string id = state.PlacedObjects.Single().Id.ToString();
        state = await world.Ok("objects/mini-fridge", new ObjectActionRequest(Guid.NewGuid(), id, null, 600));
        Assert.Contains(state.Chests, chest => chest.Id.ToString() == id && chest.Location == "MiniFridge");
        await world.Edit((s, _) =>
        {
            var chests = JsonSerializer.Deserialize<List<ChestEntry>>(s.ChestsJson)!;
            chests.Single(c => c.Location == "MiniFridge").Slots.Add(new StackEntry { Slot = 0, ItemId = "object_176", Amount = 2 });
            s.ChestsJson = JsonSerializer.Serialize(chests);
        });
        await world.Refused("objects/pickup", new ObjectActionRequest(Guid.NewGuid(), id, null, 600));
        state = await world.Ok("cook", new CookRequest(Guid.NewGuid(), "Fried Egg", 1, true));
        Assert.Equal("object_194@2", state.Crafting!.Held!.ItemId);
        Assert.Equal(0, Amount(state, "object_917"));
        // The next one is plain and does not stack on the gold one.
        await world.Refused("cook", new CookRequest(Guid.NewGuid(), "Fried Egg", 1, true));
        await world.Held("stow");
        state = await world.Ok("cook", new CookRequest(Guid.NewGuid(), "Fried Egg"));
        Assert.Equal(1, Amount(state, "object_194"));
        Assert.Equal(2, state.Cooking!.Cooked.Single().Amount);
        // Not from outside the house, nor what the Mini-Fridge holds.
        await world.StandAt("Town", 10, 8);
        await world.Refused("chests/organize", new ChestRequest(Guid.NewGuid(), id));
        await world.Refused("cook", new CookRequest(Guid.NewGuid(), "Fried Egg"));
    }

    [Fact]
    public async Task CookoutKitBurnsForADayAndUsesTheBagOnly()
    {
        using var world = await Start("craftcookout", ("object_926", 1), ("object_176", 2));
        await world.StandAt("Farm", 60, 30);
        var state = await world.Ok("objects/place", new PlaceObjectRequest(Guid.NewGuid(), "object_926", "Farm", 60, 30));
        var fire = Assert.Single(state.PlacedObjects);
        Assert.Equal("big_craftable_278", fire.ItemId);
        // No kitchen in the house, but the fire cooks.
        state = await world.Ok("cook", new CookRequest(Guid.NewGuid(), "Fried Egg", 5, true, fire.Id.ToString()));
        Assert.Equal(2, state.Crafting!.Held!.Amount);
        state = await world.NextDay();
        Assert.DoesNotContain(state.PlacedObjects, item => item.Location == "Farm");
        Assert.Equal(2, Amount(state, "object_194"));
    }

    [Fact]
    public async Task WorkbenchReachesTheChestsAroundIt()
    {
        using var world = await Start("craftbench", ("wood", 1));
        var bench = new PlacedObject(Guid.NewGuid(), "big_craftable_208", "FarmHouse", 8, 8);
        ChestEntry Chest(int x, int mapRow, int wood) => new()
        {
            Id = Guid.NewGuid(), Name = "Rương", Location = "FarmHouse", TileX = x, TileY = mapRow - 1,
            Slots = { new StackEntry { Slot = 3, ItemId = "wood", Amount = wood } }
        };
        await world.Edit((state, progress) =>
        {
            progress.PlacedObjects.Add(bench);
            state.ChestsJson = JsonSerializer.Serialize(new[] { Chest(7, 9, 2), Chest(9, 7, 4), Chest(10, 8, 50) });
        });
        // The menu's own page sees the bag alone, the bench must be near.
        Assert.Equal(1, (await world.Ok("craft", Make("Wood Path", 5, hold: false))).Inventory.Single(s => s.ItemId != "wood").Amount);
        await world.StandAt("Farm", 8, 8);
        await world.Refused("craft", Make("Wood Path", 5, station: bench.Id.ToString()));
        await world.StandAt("FarmHouse", 8, 9);
        var after = await world.Ok("craft", Make("Wood Path", 5, station: bench.Id.ToString()));
        Assert.Equal(5, after.Crafting!.Held!.Amount);
        // The lower-left chest is emptied before the upper-right one; the far one is not touched.
        Assert.Empty(after.Chests.Single(c => c.TileX == 7).Slots);
        Assert.Equal(1, after.Chests.Single(c => c.TileX == 9).Slots.Single().Amount);
        Assert.Equal(50, after.Chests.Single(c => c.TileX == 10).Slots.Single().Amount);
    }

    [Fact]
    public async Task FriendsMailTheirRecipesOneAtATime()
    {
        using var world = await Start("craftletters", ("wood", 1));
        await world.Ok("craft", Make("Wood Path", hold: false)); // saves the (empty) list of recipes known by heart
        await world.Edit((_, progress) =>
        {
            progress.FriendshipPoints["Emily"] = 7 * 250;
            progress.FriendshipPoints["Krobus"] = 3 * 250;
        });
        var state = await world.State();
        Assert.DoesNotContain("Salad", state.Cooking!.Known);
        Assert.Empty(state.Cooking.Letters);
        state = await world.NextDay();
        Assert.Equal(["Emily", "KrobusCrafting"], state.Cooking!.Letters);
        Assert.DoesNotContain("Salad", state.Cooking.Known);

        state = await world.Ok("recipe-letter", new ReadRecipeLetterRequest(Guid.NewGuid(), "Emily"));
        Assert.Contains("Salad", state.Cooking!.Known);
        Assert.DoesNotContain("Red Plate", state.Cooking.Known);
        state = await world.Ok("recipe-letter", new ReadRecipeLetterRequest(Guid.NewGuid(), "KrobusCrafting"));
        Assert.Contains("Dark Sign", state.Crafting!.Known);
        await world.Refused("recipe-letter", new ReadRecipeLetterRequest(Guid.NewGuid(), "Emily"));

        // The next recipe comes a day later, and a lost friendship unlearns nothing.
        Assert.Empty((await world.NextDay()).Cooking!.Letters);
        Assert.Equal(["Emily"], (await world.NextDay()).Cooking!.Letters);
        await world.Edit((_, progress) => progress.FriendshipPoints["Emily"] = 0);
        Assert.Contains("Salad", (await world.State()).Cooking!.Known);
    }

    /// <summary>The values of 1.5 that the official 1.6 changelog names as changed.</summary>
    [Theory]
    [InlineData("Speed-Gro", "726 1 372 1", 5, "s Farming 3")]
    [InlineData("Deluxe Speed-Gro", "725 1 393 1", 5, "s Farming 8")]
    [InlineData("Quality Fertilizer", "92 2 -4 1", 1, "s Farming 9")]
    [InlineData("Charcoal Kiln", "388 20 334 2", 1, "s Foraging 4")]
    [InlineData("Tapper", "388 40 334 2", 1, "s Foraging 3")]
    [InlineData("Worm Bin", "709 15 336 1 335 1 771 50", 1, "s Fishing 8")]
    [InlineData("Cookout Kit", "388 15 771 10 382 3", 1, "s Foraging 9")]
    public void RecipesChangedIn16HaveTheirOldValues(string name, string ingredients, int count, string condition)
    {
        var recipe = CraftingRecipeBook.Find(name)!;
        Assert.Equal(ingredients, string.Join(' ', recipe.Ingredients.Select(entry => $"{entry.Item} {entry.Count}")));
        Assert.Equal(count, recipe.OutputCount);
        Assert.Equal(condition, recipe.Condition);
    }

    [Fact]
    public void CraftingAchievementsCountRecipesOnce()
    {
        var progress = PlayerProgress.FromJson("{\"CraftedRecipes\":[\"Torch\",\"Big Chest\",\"Wedding Ring\"]}");
        Assert.Equal(1, progress.CraftCounts["Torch"]);
        foreach (var recipe in CraftingRecipeBook.Every.Where(r => r.Name is not ("Torch" or "Chest" or "Wedding Ring")))
            progress.CraftedRecipes.Add(recipe.Name);
        GameProgression.Evaluate(progress, 0);
        Assert.Contains(21, progress.Achievements);
        Assert.DoesNotContain(22, progress.Achievements);
        progress.CraftedRecipes.Add("Chest");
        GameProgression.Evaluate(progress, 0);
        Assert.Contains(22, progress.Achievements);
    }
}
