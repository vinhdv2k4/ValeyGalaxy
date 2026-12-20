using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

[Collection("Database")]
public sealed class CookingTests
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

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        public async Task<HttpResponseMessage> Cook(string recipe)
        {
            // The kitchen is used inside the farmhouse.
            (await Client.PostAsJsonAsync("/api/world/presence/sync",
                new { location = "FarmHouse", x = 4.5f, y = -4.5f, facingX = 0, facingY = -1 })).EnsureSuccessStatusCode();
            return await Client.PostAsJsonAsync("/api/game/cook", new CookRequest(Guid.NewGuid(), recipe));
        }
    }

    private static async Task<World> Start(string name, bool kitchen, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-cooking-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "cooking.db"),
            "CookingTestsSecret_2026_LongEnoughToSign");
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
        await world.Edit((state, progress) =>
        {
            state.BagSize = 36;
            state.InventoryJson = JsonSerializer.Serialize(items.Select((item, slot) =>
                new StackEntry { Slot = slot, ItemId = item.Id, Amount = item.Amount }).ToList());
            if (kitchen) progress.HouseLevelBase = 1;
        });
        return world;
    }

    [Fact]
    public async Task FriedEggIsKnownFromTheStartAndCookedInTheKitchen()
    {
        using var world = await Start("cookegg", kitchen: true, ("object_176", 2));
        var before = await world.State();
        Assert.Contains("Fried Egg", before.Cooking!.Known);
        Assert.DoesNotContain("Omelet", before.Cooking.Known);

        using var cooked = await world.Cook("Fried Egg");
        Assert.True(cooked.IsSuccessStatusCode, await cooked.Content.ReadAsStringAsync());
        var after = (await cooked.Content.ReadFromJsonAsync<GameSnapshot>())!;
        Assert.Equal(1, after.Inventory.Single(s => s.ItemId == "object_176").Amount);
        Assert.Equal(1, after.Inventory.Single(s => s.ItemId == "object_194").Amount);
        Assert.Equal(1, after.Cooking!.Cooked.Single(c => c.ItemId == "194").Amount);

        // An unknown recipe cannot be cooked even with the ingredients.
        using var omelet = await world.Cook("Omelet");
        Assert.False(omelet.IsSuccessStatusCode);
    }

    [Fact]
    public async Task NoKitchenBeforeTheFirstHouseUpgrade()
    {
        using var world = await Start("cooknokitchen", kitchen: false, ("object_176", 1));
        using var cooked = await world.Cook("Fried Egg");
        Assert.False(cooked.IsSuccessStatusCode);
        using var fridge = await world.Client.PostAsJsonAsync("/api/game/fridge", new CookingRequest(Guid.NewGuid()));
        Assert.False(fridge.IsSuccessStatusCode);
    }

    [Fact]
    public async Task IngredientsComeFromTheBagFirstThenTheFridge()
    {
        // Complete Breakfast: Fried Egg, any milk, Hashbrowns, Pancakes.
        using var world = await Start("cookfridge", kitchen: true, ("object_194", 1), ("object_184", 1));
        using (var opened = await world.Client.PostAsJsonAsync("/api/game/fridge", new CookingRequest(Guid.NewGuid())))
            Assert.True(opened.IsSuccessStatusCode, await opened.Content.ReadAsStringAsync());
        var state = await world.State();
        string fridgeId = state.Cooking!.FridgeId!;
        Assert.Contains(state.Chests, chest => chest.Id.ToString() == fridgeId && chest.Location == "Fridge");
        await world.Edit((s, progress) =>
        {
            var chests = JsonSerializer.Deserialize<List<ChestEntry>>(s.ChestsJson)!;
            chests.Single(c => c.Location == "Fridge").Slots.AddRange(new[]
            {
                new StackEntry { Slot = 0, ItemId = "object_210", Amount = 1 },
                new StackEntry { Slot = 1, ItemId = "object_211", Amount = 2 },
                new StackEntry { Slot = 2, ItemId = "object_184", Amount = 3 }
            });
            s.ChestsJson = JsonSerializer.Serialize(chests);
            progress.Cooking = new CookingState { LearnedRecipes = { "Complete Breakfast" } };
        });

        using var cooked = await world.Cook("Complete Breakfast");
        Assert.True(cooked.IsSuccessStatusCode, await cooked.Content.ReadAsStringAsync());
        var after = (await cooked.Content.ReadFromJsonAsync<GameSnapshot>())!;
        Assert.Contains(after.Inventory, s => s.ItemId == "object_201" && s.Amount == 1);
        Assert.DoesNotContain(after.Inventory, s => s.ItemId is "object_194" or "object_184");
        var fridge = after.Chests.Single(c => c.Location == "Fridge");
        Assert.DoesNotContain(fridge.Slots, s => s.ItemId == "object_210");
        Assert.Equal(1, fridge.Slots.Single(s => s.ItemId == "object_211").Amount);
        // The milk in the bag was used, the fridge's milk is untouched.
        Assert.Equal(3, fridge.Slots.Single(s => s.ItemId == "object_184").Amount);

        using var again = await world.Cook("Complete Breakfast");
        Assert.False(again.IsSuccessStatusCode);
    }

    [Fact]
    public async Task QueenOfSauceTeachesTheRecipeOfTheWeekOnSundays()
    {
        using var world = await Start("cooktv", kitchen: false);
        await world.Edit((state, _) => state.GameDay = 7);
        var sunday = await world.State();
        Assert.Equal("Stir Fry", sunday.Cooking!.TvRecipe);
        using (var watched = await world.Client.PostAsJsonAsync("/api/game/cooking/queen-of-sauce", new CookingRequest(Guid.NewGuid())))
        {
            Assert.True(watched.IsSuccessStatusCode, await watched.Content.ReadAsStringAsync());
            Assert.Contains("Stir Fry", (await watched.Content.ReadFromJsonAsync<GameSnapshot>())!.Cooking!.Known);
        }

        // Week 4 (Spring 28, year 1) is the Omelet; day 224 is week 32.
        await world.Edit((state, _) => state.GameDay = 28);
        Assert.Equal("Omelet", (await world.State()).Cooking!.TvRecipe);
        await world.Edit((state, _) => state.GameDay = 224);
        Assert.Equal("Shrimp Cocktail", (await world.State()).Cooking!.TvRecipe);

        // Monday: no show. The first Wednesday is not a rerun either.
        await world.Edit((state, _) => state.GameDay = 8);
        Assert.Null((await world.State()).Cooking!.TvRecipe);
        using (var none = await world.Client.PostAsJsonAsync("/api/game/cooking/queen-of-sauce", new CookingRequest(Guid.NewGuid())))
            Assert.False(none.IsSuccessStatusCode);
        await world.Edit((state, _) => state.GameDay = 3);
        Assert.Null((await world.State()).Cooking!.TvRecipe);

        // A Wednesday rerun picks a past week the farmer has not learned: by day 17 only weeks 1-2 aired.
        await world.Edit((state, _) => state.GameDay = 17);
        Assert.Equal("Coleslaw", (await world.State()).Cooking!.TvRecipe);
    }

    [Fact]
    public async Task FriendshipAndSkillRecipesAreKnown()
    {
        using var world = await Start("cookfriends", kitchen: true);
        await world.Edit((state, progress) =>
        {
            progress.FriendshipPoints["Emily"] = 3 * 250;
            state.SkillsJson = JsonSerializer.Serialize(new[] { 1300, 0, 0, 0, 0 });
        });
        var known = (await world.State()).Cooking!.Known;
        Assert.Contains("Salad", known);
        Assert.Contains("Farmer's Lunch", known);
        Assert.DoesNotContain("Red Plate", known);
    }
}
