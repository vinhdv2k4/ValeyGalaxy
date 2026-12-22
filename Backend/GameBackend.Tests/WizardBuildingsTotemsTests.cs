using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The Wizard's magical buildings, the Magic Ink, the Gold Clock and the totems (WizardBuildings.cs).</summary>
[Collection("Database")]
public sealed class WizardBuildingsTotemsTests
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

        public async Task Move(string location, int tileX, int tileY) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync",
                new WorldPlayerSyncRequest(tileX + 0.5f, -tileY - 0.5f, 0, 1, location))).EnsureSuccessStatusCode();

        public Task<HttpResponseMessage> Build(string kind, int x, int y) =>
            Client.PostAsJsonAsync("/api/game/wizard/build", new WizardBuildRequest(Guid.NewGuid(), kind, x, y));

        public Task<HttpResponseMessage> UseTotem(int slot, string itemId) =>
            Client.PostAsJsonAsync("/api/game/totem/use", new TotemUseRequest(Guid.NewGuid(), slot, itemId));

        public async Task<GameSnapshot> Advance(int day)
        {
            using var response = await Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
        }
    }

    private static async Task<World> Start(string name, long money, params (string Id, int Amount)[] items)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-wizard-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "wizard.db"),
            "WizardBuildingsTotemsTestsSecret_2026_LongEnough");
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
            FarmSiteHelper.ClearMapDebris(progress, 35, 15, 25, 15);
            state.BagSize = 36;
            state.Money = money;
            state.InventoryJson = JsonSerializer.Serialize(items.Select((item, slot) =>
                new StackEntry { Slot = slot, ItemId = item.Id, Amount = item.Amount }).ToList());
        });
        return world;
    }

    [Fact]
    public async Task TheWizardsBookNeedsMagicInkAndBuildsObelisksOnTheSpot()
    {
        using var world = await Start("merlin", 1_100_000, ("object_337", 30), ("object_86", 10),
            ("object_88", 10), ("object_90", 10), ("object_268", 9), ("fiber", 100), ("stone", 200));

        // Away from the book, then without the Magic Ink: nothing.
        await world.Move("WizardHouse", 8, 20);
        // The bushes at (39-40, 21) stay; the obelisks stand right of them.
        using (var far = await world.Build("EarthObelisk", 42, 20))
            Assert.Equal(HttpStatusCode.BadRequest, far.StatusCode);
        await world.Move("WizardHouse", 2, 14);
        using (var noInk = await world.Build("EarthObelisk", 42, 20))
            Assert.Equal(HttpStatusCode.BadRequest, noInk.StatusCode);

        // The Magic Ink waits in the Witch's Hut (4, 11), picked up once.
        await world.Move("WitchHut", 4, 12);
        using (var ink = await world.Client.PostAsJsonAsync("/api/game/wizard/magic-ink", new MagicInkRequest(Guid.NewGuid())))
            Assert.True(ink.IsSuccessStatusCode, await ink.Content.ReadAsStringAsync());
        using (var again = await world.Client.PostAsJsonAsync("/api/game/wizard/magic-ink", new MagicInkRequest(Guid.NewGuid())))
            Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);

        await world.Move("WizardHouse", 2, 14);
        using (var earth = await world.Build("EarthObelisk", 42, 20))
            Assert.True(earth.IsSuccessStatusCode, await earth.Content.ReadAsStringAsync());
        // Built magically: finished today, no Robin involved.
        var built = await world.State();
        var obelisk = Assert.Single(built.RanchHomes);
        Assert.Equal("EarthObelisk", obelisk.Kind);
        Assert.Equal(1, obelisk.Level);
        Assert.Equal((3, 2), (obelisk.Width, obelisk.Height));
        Assert.Equal(600_000, built.Money);
        Assert.Equal(20, built.Inventory.Single(s => s.ItemId == "object_337").Amount);
        Assert.DoesNotContain(built.Inventory, s => s.ItemId == "object_86");

        // Overlapping sites and missing materials are refused.
        using (var overlap = await world.Build("JunimoHut", 43, 20))
            Assert.Equal(HttpStatusCode.BadRequest, overlap.StatusCode);
        using (var water = await world.Build("WaterObelisk", 48, 20))
            Assert.Equal(HttpStatusCode.BadRequest, water.StatusCode);
        // The Junimo Hut: 20,000g, 200 stone, 9 starfruit, 100 fiber.
        using (var hut = await world.Build("JunimoHut", 48, 20))
            Assert.True(hut.IsSuccessStatusCode, await hut.Content.ReadAsStringAsync());
        var after = await world.State();
        Assert.Equal(580_000, after.Money);
        Assert.Contains(after.RanchHomes, home => home.Kind == "JunimoHut" && home.Level == 1);
        Assert.DoesNotContain(after.Inventory, s => s.ItemId is "fiber" or "stone" or "object_268");
        // The Desert Obelisk costs 1,000,000g.
        using (var desert = await world.Build("DesertObelisk", 54, 20))
            Assert.Equal(HttpStatusCode.BadRequest, desert.StatusCode);

        // Robin does not build the Wizard's buildings.
        await world.Move("ScienceHouse", 8, 19);
        using (var robin = await world.Client.PostAsJsonAsync("/api/game/ranch/build",
                   new RanchBuildRequest(Guid.NewGuid(), "GoldClock", 1, null, 30, 30)))
            Assert.Equal(HttpStatusCode.BadRequest, robin.StatusCode);

        // The Wizard's menu moves buildings like Robin's.
        await world.Move("WizardHouse", 2, 14);
        using (var move = await world.Client.PostAsJsonAsync("/api/game/ranch/move",
                   new RanchMoveRequest(Guid.NewGuid(), obelisk.Id.ToString(), 40, 25)))
            Assert.True(move.IsSuccessStatusCode, await move.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TheGoldClockKeepsNewWeedsAndStonesOffTheFarm()
    {
        async Task<int> NewMonthDebris(bool goldClock)
        {
            using var world = await Start(goldClock ? "clockmaker" : "noclock", 0);
            await world.Edit((state, progress) =>
            {
                state.GameDay = 28;
                if (goldClock) progress.RanchHomes.Add(new RanchBuilding(Guid.NewGuid(), "GoldClock", 40, 20, 0, 1, 1));
            });
            var summer = await world.Advance(29);
            return summer.FarmDebris.Count(d => d.Kind is "weed" or "stone" or "twig");
        }

        Assert.True(await NewMonthDebris(false) > 0);
        Assert.Equal(0, await NewMonthDebris(true));
    }

    [Fact]
    public async Task TotemsAreCraftedAtTheirForagingLevelsAndUsedUp()
    {
        using var world = await Start("shaman", 0, ("object_709", 5), ("object_340", 2), ("fiber", 40),
            ("object_335", 1), ("stone", 25), ("object_432", 2), ("object_726", 10));
        await world.Edit((state, progress) =>
        {
            state.GameDay = 5;
            state.SkillsJson = JsonSerializer.Serialize(new[] { 0, 0, 4800, 0, 0 }); // Foraging 7
        });
        // Warp Totem: Farm needs Foraging 8; Mountains 7; Rain Totem 9.
        using (var farm = await world.Client.PostAsJsonAsync("/api/game/craft", new CraftItemRequest(Guid.NewGuid(), "Warp Totem: Farm")))
            Assert.Equal(HttpStatusCode.BadRequest, farm.StatusCode);
        using (var mountains = await world.Client.PostAsJsonAsync("/api/game/craft", new CraftItemRequest(Guid.NewGuid(), "Warp Totem: Mountains")))
            Assert.True(mountains.IsSuccessStatusCode, await mountains.Content.ReadAsStringAsync());
        using (var rainEarly = await world.Client.PostAsJsonAsync("/api/game/craft", new CraftItemRequest(Guid.NewGuid(), "Rain Totem")))
            Assert.Equal(HttpStatusCode.BadRequest, rainEarly.StatusCode);
        await world.Edit((state, _) => state.SkillsJson = JsonSerializer.Serialize(new[] { 0, 0, 10000, 0, 0 }));
        using (var rain = await world.Client.PostAsJsonAsync("/api/game/craft", new CraftItemRequest(Guid.NewGuid(), "Rain Totem")))
            Assert.True(rain.IsSuccessStatusCode, await rain.Content.ReadAsStringAsync());
        using (var farm = await world.Client.PostAsJsonAsync("/api/game/craft", new CraftItemRequest(Guid.NewGuid(), "Warp Totem: Farm")))
            Assert.True(farm.IsSuccessStatusCode, await farm.Content.ReadAsStringAsync());

        var crafted = await world.State();
        var warp = crafted.Inventory.Single(s => s.ItemId == "object_689");
        using (var wrongSlot = await world.UseTotem(warp.Slot + 20, "object_689"))
            Assert.Equal(HttpStatusCode.BadRequest, wrongSlot.StatusCode);
        using (var notTotem = await world.UseTotem(crafted.Inventory.Single(s => s.ItemId == "fiber").Slot, "fiber"))
            Assert.Equal(HttpStatusCode.BadRequest, notTotem.StatusCode);
        using (var used = await world.UseTotem(warp.Slot, "object_689"))
            Assert.True(used.IsSuccessStatusCode, await used.Content.ReadAsStringAsync());
        Assert.DoesNotContain((await world.State()).Inventory, s => s.ItemId == "object_689");
    }

    [Fact]
    public async Task TheRainTotemBringsRainTomorrowButNotOnAFestivalEve()
    {
        using var world = await Start("raindancer", 0, ("object_681", 4));

        // Spring 12: tomorrow is the Egg Festival, so the totem is used up for nothing.
        await world.Edit((state, _) => state.GameDay = 12);
        using (var eve = await world.UseTotem(0, "object_681"))
            Assert.True(eve.IsSuccessStatusCode, await eve.Content.ReadAsStringAsync());
        var festival = await world.State();
        Assert.Equal(DailyEvents.FarmWeather.Festival, festival.Weather!.Tomorrow);
        Assert.Equal(3, festival.Inventory.Single(s => s.ItemId == "object_681").Amount);

        // Spring 9: rain tomorrow, and it rains when the day comes.
        await world.Edit((state, _) => state.GameDay = 9);
        using (var rain = await world.UseTotem(0, "object_681"))
            Assert.True(rain.IsSuccessStatusCode, await rain.Content.ReadAsStringAsync());
        Assert.Equal(DailyEvents.FarmWeather.Rain, (await world.State()).Weather!.Tomorrow);
        var tomorrow = await world.Advance(10);
        Assert.Equal(DailyEvents.FarmWeather.Rain, tomorrow.Weather!.Today);

        // Spring 28: getWeatherModificationsForDate keeps the first day of a season clear.
        await world.Edit((state, _) => state.GameDay = 28);
        using (var lastDay = await world.UseTotem(0, "object_681"))
            Assert.True(lastDay.IsSuccessStatusCode, await lastDay.Content.ReadAsStringAsync());
        Assert.Equal(DailyEvents.FarmWeather.Clear, (await world.State()).Weather!.Tomorrow);
    }
}
