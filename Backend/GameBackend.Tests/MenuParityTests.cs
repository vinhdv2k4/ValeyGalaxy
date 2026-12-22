using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity module 25 (menus): what the inventory page does with the item on the cursor, and the organize button.</summary>
[Collection("Database")]
public sealed class MenuParityTests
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

        public Task Bag(int size, params (int Slot, string Id, int Amount)[] items) => Edit((state, _) =>
        {
            state.BagSize = size;
            state.InventoryJson = JsonSerializer.Serialize(items.Select(item => new StackEntry
                { Slot = item.Slot, ItemId = item.Id, Amount = item.Amount }).ToList());
        });

        public async Task<GameSnapshot> Ok(string path, object body)
        {
            using var response = await Client.PostAsJsonAsync("/api/game/" + path, body);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
        }

        public Task<GameSnapshot> Held(string action, int slot = -1, bool half = false, string? target = null) =>
            Ok("held", new HeldItemRequest(Guid.NewGuid(), action, slot, half, target));

        public async Task Refused(string action, int slot = -1, string? target = null)
        {
            using var response = await Client.PostAsJsonAsync("/api/game/held", new HeldItemRequest(Guid.NewGuid(), action, slot, false, target));
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    private static async Task<World> Start()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-menus-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "menus.db"), "MenuParityTestsSecret_2026_LongEnoughToSign!!");
        var client = factory.CreateClient();
        string name = "menu_" + Guid.NewGuid().ToString("N")[..8];
        var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
        registration.EnsureSuccessStatusCode();
        var account = await registration.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", account.GetProperty("token").GetString());
        await client.GetFromJsonAsync<JsonElement>("/api/game/state");
        using var scope = factory.Services.CreateScope();
        var id = await scope.ServiceProvider.GetRequiredService<GameDb>().Users.Where(u => u.Username == name).Select(u => u.Id).SingleAsync();
        return new World { Directory = directory, Factory = factory, Client = client, UserId = id };
    }

    /// <summary>LoadGameMenu's clock (Farmer.millisecondsPlayed): the server's own time between two saves, never what the client says.</summary>
    [Fact]
    public async Task PlayTimeIsCountedByTheServer()
    {
        using var world = await Start();
        async Task<long> Played() => (await world.Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.PlayedMs;
        async Task Save() => (await world.Client.PostAsJsonAsync("/api/game/session", new
        {
            Day = 1, Time = 900, Location = "Farm", X = 1f, Y = 1f, FacingX = 0f, FacingY = -1f, Stamina = 200, Health = 100,
            PlayedMs = 999_999_999L, SavedUtc = DateTime.UtcNow.AddYears(-1)
        })).EnsureSuccessStatusCode();
        Task Ago(int seconds) => world.Edit((state, _) =>
            state.SessionJson = JsonSerializer.Serialize(PlayerSession.Parse(state.SessionJson)! with { SavedUtc = DateTime.UtcNow.AddSeconds(-seconds) }));
        Assert.Equal(0, await Played());
        await Save();
        Assert.Equal(0, await Played());
        await Ago(30);
        await Save();
        long played = await Played();
        Assert.InRange(played, 30_000, 40_000);
        // The game was closed in between.
        await Ago(3600);
        await Save();
        Assert.Equal(played, await Played());
    }

    /// <summary>A held item survives a lost connection, comes back into the bag by "stow" and at the end of the day, on the ground with a full bag.</summary>
    [Fact]
    public async Task TheHeldItemIsNeverLostOrDoubled()
    {
        using var world = await Start();
        await world.Bag(12, (0, "wood", 7));
        var click = new HeldItemRequest(Guid.NewGuid(), "click", 0, false, null);
        await world.Ok("held", click);
        // Sent again after an answer that never came.
        var state = await world.Ok("held", click);
        Assert.Equal(("wood", 7), (state.Crafting!.Held!.ItemId, state.Crafting.Held.Amount));
        Assert.Empty(state.Inventory);
        // Signed in again: still in the hand.
        state = (await world.Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
        Assert.Equal(7, state.Crafting!.Held!.Amount);
        state = await world.Held("stow");
        Assert.Equal([(0, "wood", 7)], Bag(state));
        state = await world.Held("stow");
        Assert.Equal([(0, "wood", 7)], Bag(state));

        await world.Held("click", 0);
        state = await world.Ok("day/advance", new AdvanceDayRequest(Guid.NewGuid(), 2));
        Assert.Null(state.Crafting?.Held);
        Assert.Equal([(0, "wood", 7)], Bag(state));

        // A full bag: what does not fit lies on the ground where the farmer stands, never both.
        await world.Held("click", 0);
        await world.Bag(12, Enumerable.Range(0, 12).Select(slot => (slot, "object_" + (60 + slot * 2), 1)).ToArray());
        (await world.Client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(64.5f, -16.5f, 0, 1, "Farm"))).EnsureSuccessStatusCode();
        state = await world.Held("stow");
        Assert.Equal(12, state.Inventory.Count);
        Assert.Null(state.Crafting?.Held);
        await world.Edit((_, progress) => Assert.Equal(7, Assert.Single(progress.FruitTreeDrops, drop => drop.ItemId == "wood").Amount));
    }

    private static (int, string, int)[] Bag(GameSnapshot state) =>
        state.Inventory.OrderBy(s => s.Slot).Select(s => (s.Slot, s.ItemId, s.Amount)).ToArray();

    [Fact]
    public async Task EquipmentSlotsSwapWithTheCursor()
    {
        using var world = await Start();
        await world.Bag(12, (0, "object_517", 1), (1, "object_519", 1), (2, "boot_504", 1), (3, "stone", 5));
        await world.Held("click", 0);
        await world.Refused("equip", target: "hat");
        var state = await world.Held("equip", target: "leftRing");
        Assert.Equal("object_517", state.Equipment.LeftRing);
        Assert.Null(state.Crafting!.Held);
        await world.Held("click", 1);
        state = await world.Held("equip", target: "leftRing");
        Assert.Equal("object_519", state.Equipment.LeftRing);
        Assert.Equal("object_517", state.Crafting!.Held!.ItemId);
        await world.Held("click", 0);
        // Taken off with Shift it goes into the first empty slot, else to the cursor.
        state = await world.Held("equip", half: true, target: "leftRing");
        Assert.Null(state.Equipment.LeftRing);
        Assert.Equal([(0, "object_517", 1), (1, "object_519", 1), (2, "boot_504", 1), (3, "stone", 5)], Bag(state));
        await world.Refused("equip", target: "leftRing");
        await world.Held("click", 3);
        await world.Refused("equip", target: "boots");
    }

    [Fact]
    public async Task ShiftClickWearsOrMovesBetweenRows()
    {
        using var world = await Start();
        await world.Bag(24, (0, "object_517", 1), (1, "object_519", 1), (2, "object_518", 1), (3, "stone", 5), (12, "wood", 3), (14, "stone", 7));
        var state = await world.Held("shift", 0);
        Assert.Equal("object_517", state.Equipment.LeftRing);
        state = await world.Held("shift", 1);
        Assert.Equal("object_519", state.Equipment.RightRing);
        state = await world.Held("shift", 2);
        Assert.Equal((13, "object_518", 1), Bag(state).Single(s => s.Item2 == "object_518"));
        state = await world.Held("shift", 3);
        Assert.Contains((14, "stone", 12), Bag(state));
        state = await world.Held("shift", 12);
        Assert.Contains((0, "wood", 3), Bag(state));
        Assert.Null(state.Crafting?.Held);
        await world.Refused("shift", 5);
        // A bag of one row has nowhere else: it stays on the cursor.
        await world.Bag(12, (4, "wood", 3));
        state = await world.Held("shift", 4);
        Assert.Equal("wood", state.Crafting!.Held!.ItemId);
        Assert.Empty(state.Inventory);
    }

    [Fact]
    public async Task RodAndSlingshotSwapTheirPiecesWithTheCursor()
    {
        using var world = await Start();
        await world.Edit((_, progress) => progress.FishingRod = new FishingRodState { UpgradeLevel = 3 });
        await world.Bag(12, (0, "fishing_rod", 1), (1, "object_685", 40), (2, "object_703", 10), (3, "object_686", 1),
            (4, "weapon_32", 1), (5, "stone", 30), (6, "wood", 2), (7, "object_685", 990));
        await world.Refused("attach", 0);
        await world.Held("click", 1);
        await world.Refused("attach", 4);
        var state = await world.Held("attach", 0);
        Assert.Equal(("object_685", 40), (state.FishingRod.Bait, state.FishingRod.BaitAmount));
        Assert.Null(state.Crafting?.Held);
        await world.Held("click", 7);
        state = await world.Held("attach", 0);
        Assert.Equal(999, state.FishingRod.BaitAmount);
        Assert.Equal(31, state.Crafting!.Held!.Amount);
        await world.Held("click", 1);
        await world.Held("click", 2);
        state = await world.Held("attach", 0);
        Assert.Equal("object_703", state.FishingRod.Bait);
        Assert.Equal(("object_685", 999), (state.Crafting!.Held!.ItemId, state.Crafting.Held.Amount));
        await world.Held("click", 2);
        await world.Held("click", 3);
        state = await world.Held("attach", 0);
        Assert.Equal("object_686", state.FishingRod.Tackle);
        state = await world.Held("attach", 0);
        Assert.Equal("object_703", state.Crafting!.Held!.ItemId);
        await world.Held("click", 3);
        state = await world.Held("attach", 0);
        Assert.Equal("object_686", state.Crafting!.Held!.ItemId);
        Assert.Null(state.FishingRod.Tackle);
        await world.Held("click", 7);

        await world.Held("click", 5);
        await world.Held("attach", 4);
        await world.Held("click", 6);
        state = await world.Held("attach", 4);
        Assert.Equal(("stone", 30), (state.Crafting!.Held!.ItemId, state.Crafting.Held.Amount));
        await world.Held("click", 5);
        state = await world.Held("attach", 4);
        Assert.Equal(("wood", 2), (state.Crafting!.Held!.ItemId, state.Crafting.Held.Amount));
        await world.Refused("click", 99);
    }

    [Fact]
    public async Task TackleTakenOffKeepsItsWear()
    {
        using var world = await Start();
        await world.Edit((_, progress) => progress.FishingRod = new FishingRodState
            { UpgradeLevel = 3, Tackle = new TackleState { ItemId = "object_686", Uses = 15 } });
        await world.Bag(12, (0, "fishing_rod", 1), (1, "object_687", 1));
        await world.Held("attach", 0);
        var state = await world.Held("attach", 0);
        Assert.Equal(("object_686", 15), (state.FishingRod.Tackle, state.FishingRod.TackleUses));
        // Another kind goes on fresh; the worn one is worn still when it comes back.
        await world.Held("click", 1);
        state = await world.Held("attach", 0);
        Assert.Equal(("object_687", 0), (state.FishingRod.Tackle, state.FishingRod.TackleUses));
        Assert.Equal("object_686", state.Crafting!.Held!.ItemId);
        await world.Held("click", 1);
        await world.Held("click", 1);
        state = await world.Held("attach", 0);
        Assert.Equal(("object_686", 15), (state.FishingRod.Tackle, state.FishingRod.TackleUses));
        await world.Held("stow", -1);
        // Thrown away, its wear is forgotten: a new one is new.
        await world.Held("attach", 0);
        await world.Held("trash", -1);
        await world.Bag(12, (0, "fishing_rod", 1), (1, "object_686", 1));
        await world.Held("click", 1);
        state = await world.Held("attach", 0);
        Assert.Equal(("object_686", 0), (state.FishingRod.Tackle, state.FishingRod.TackleUses));
    }

    [Fact]
    public async Task OrganizeFollowsItemCompareTo()
    {
        using var world = await Start();
        await world.Bag(24, (0, "stone", 5), (1, "weapon_0", 1), (2, "object_517", 1), (3, "parsnip", 2), (4, "object_60", 1),
            (6, "axe", 1), (7, "stone", 10), (8, "big_craftable_8", 1), (9, "parsnip@2", 1), (10, "object_145", 3), (11, "hat_1", 1));
        var state = await world.Ok("inventory/organize", new BackpackRequest(Guid.NewGuid()));
        Assert.Equal([(0, "weapon_0", 1), (1, "axe", 1), (2, "object_60", 1), (3, "object_145", 3), (4, "big_craftable_8", 1),
            (5, "stone", 15), (6, "parsnip@2", 1), (7, "parsnip", 2), (8, "hat_1", 1), (9, "object_517", 1)], Bag(state));
    }

    [Fact]
    public async Task SomeThingsCannotBeThrownAway()
    {
        using var world = await Start();
        await world.Bag(12, (0, "object_460", 1), (1, "axe", 1), (2, "weapon_0", 1));
        for (int slot = 0; slot < 2; slot++)
        {
            await world.Held("click", slot);
            await world.Refused("trash");
            await world.Refused("drop");
            await world.Held("click", slot);
        }
        await world.Held("click", 2);
        await world.Refused("drop");
        var state = await world.Held("trash");
        Assert.Equal(2, state.Inventory.Count);
        Assert.Null(state.Crafting?.Held);
    }

    [Fact]
    public async Task TheProfileKnowsTheGiftsGivenAndTheBirthday()
    {
        using var world = await Start();
        // An old save has no gift log at all.
        await world.Edit((_, progress) => progress.GiftedItems = null!);
        await world.Bag(12, (0, "object_66", 1), (1, "object_330", 5));
        await world.Ok("npc/gift", new NpcGiftRequest(Guid.NewGuid(), "Abigail", 0, "object_66"));
        await world.Ok("npc/gift", new NpcGiftRequest(Guid.NewGuid(), "Emily", 1, "object_330"));
        var friends = (await world.Client.GetFromJsonAsync<JsonElement>("/api/game/npc/friendships")).GetProperty("friends").EnumerateArray()
            .ToDictionary(friend => friend.GetProperty("npcName").GetString()!);
        var gift = Assert.Single(friends["Abigail"].GetProperty("gifts").EnumerateArray());
        Assert.Equal((66, -2, (int)GiftTaste.Like), (gift.GetProperty("item").GetInt32(), gift.GetProperty("category").GetInt32(), gift.GetProperty("taste").GetInt32()));
        Assert.Equal((2, 13), (friends["Abigail"].GetProperty("birthdaySeason").GetInt32(), friends["Abigail"].GetProperty("birthdayDay").GetInt32()));
        Assert.Equal(330, Assert.Single(friends["Emily"].GetProperty("gifts").EnumerateArray()).GetProperty("item").GetInt32());
    }

    [Fact]
    public async Task MuseumPiecesAreCountedAsTheyAreFound()
    {
        using var world = await Start();
        static int Found(GameSnapshot state) => state.PiecesFound.SingleOrDefault(piece => piece.ItemId == "80")?.Amount ?? 0;
        await world.Bag(12, (0, "object_80", 2), (1, "stone", 1));
        // On the cursor and back it is still the same two.
        Assert.Equal(2, Found(await world.Held("click", 0)));
        Assert.Equal(2, Found(await world.Held("click", 3)));
        await world.Bag(12, (3, "object_80", 5));
        Assert.Equal(5, Found(await world.Held("click", 3)));
        Assert.Equal(5, Found(await world.Held("trash")));
        await world.Bag(12, (0, "object_80", 1));
        Assert.Equal(6, Found(await world.Held("click", 0)));
    }

    /// <summary>ItemGrabMenu over a chest: the colour picker, a full bag, and the item on the cursor.</summary>
    [Fact]
    public async Task ChestsTakeAColourAndTheHeldItem()
    {
        using var world = await Start();
        var chest = new ChestEntry { Id = Guid.NewGuid(), Name = "Rương", Location = "FarmHouse", TileX = 5, TileY = 5, Slots = [new() { Slot = 3, ItemId = "wood", Amount = 7 }] };
        var hut = new ChestEntry { Id = Guid.NewGuid(), Name = "Lều", Location = "JunimoHut" };
        await world.Edit((state, _) => state.ChestsJson = JsonSerializer.Serialize(new[] { chest, hut }));
        await world.Bag(12, Enumerable.Range(0, 12).Select(slot => (slot, "object_" + (60 + slot * 2), 1)).ToArray());
        async Task<System.Net.HttpStatusCode> Post(string action, object body) =>
            (await world.Client.PostAsJsonAsync("/api/game/chests/" + action, body)).StatusCode;
        string id = chest.Id.ToString();
        ChestColorRequest Colour(string box, int color) => new(Guid.NewGuid(), box, color);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, await Post("color", Colour(id, 4))); // not in the house
        (await world.Client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(6.5f, -5.5f, 0, 1, "FarmHouse"))).EnsureSuccessStatusCode();
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, await Post("color", Colour(id, 21)));
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, await Post("color", Colour(hut.Id.ToString(), 4)));
        var after = await world.Ok("chests/color", Colour(id, 4));
        Assert.Equal(4, after.Chests.Single(c => c.Id == chest.Id).Color);

        // What a full bag does not take stays on the cursor; nothing more can be taken then.
        after = await world.Ok("chests/quick-move", new ChestQuickMoveRequest(Guid.NewGuid(), id, true, 3, 4));
        Assert.Equal(("wood", 4), (after.Crafting!.Held!.ItemId, after.Crafting.Held.Amount));
        Assert.Equal(3, after.Chests.Single(c => c.Id == chest.Id).Slots.Single().Amount);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, await Post("quick-move", new ChestQuickMoveRequest(Guid.NewGuid(), id, true, 3, 0)));
        after = await world.Ok("chests/quick-move", new ChestQuickMoveRequest(Guid.NewGuid(), id, false, -1, 0));
        Assert.Null(after.Crafting!.Held);
        Assert.Equal(7, after.Chests.Single(c => c.Id == chest.Id).Slots.Single().Amount);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, await Post("quick-move", new ChestQuickMoveRequest(Guid.NewGuid(), id, false, -1, 0)));
    }

    /// <summary>GeodeMenu: the geode is broken from the cursor, once for a request sent twice, and never with a full bag.</summary>
    [Fact]
    public async Task ClintBreaksTheHeldGeode()
    {
        using var world = await Start();
        await world.Edit((state, _) => state.Money = 60);
        await world.Bag(12, (0, "object_535", 2));
        await world.Held("click", 0);
        SellRequest Geode() => new(Guid.NewGuid(), -1, "object_535", 1);
        async Task<System.Net.HttpStatusCode> Post(SellRequest body) =>
            (await world.Client.PostAsJsonAsync("/api/game/blacksmith/geode", body)).StatusCode;
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, await Post(Geode())); // not at the counter
        (await world.Client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(3.5f, -14.5f, 0, 1, "Blacksmith"))).EnsureSuccessStatusCode();
        var first = Geode();
        var after = await world.Ok("blacksmith/geode", first);
        Assert.Equal((35, 1), ((int)after.Money, after.Crafting!.Held!.Amount));
        Assert.NotNull(after.GeodeReward);
        after = await world.Ok("blacksmith/geode", first);
        Assert.Equal((35, 1), ((int)after.Money, after.Crafting!.Held!.Amount));

        await world.Bag(12, Enumerable.Range(0, 12).Select(slot => (slot, "weapon_12", 1)).ToArray());
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, await Post(Geode()));
        await world.Bag(12);
        after = await world.Ok("blacksmith/geode", Geode());
        Assert.Null(after.Crafting!.Held);
        Assert.Equal(after.GeodeReward!.ItemId, Assert.Single(after.Inventory).ItemId);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, await Post(Geode()));
    }
}
