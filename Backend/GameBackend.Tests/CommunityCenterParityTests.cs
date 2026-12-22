using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity module 20: the Junimo notes, the night after a room is finished, the abandoned JojaMart and Robin's town projects.</summary>
[Collection("Database")]
public sealed class CommunityCenterParityTests
{
    private sealed class World : IDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "doan-center-" + Guid.NewGuid().ToString("N"));
        public readonly Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory;
        public readonly HttpClient Client;

        private World()
        {
            Directory.CreateDirectory(directory);
            Factory = DatabaseTestServer.Create(Path.Combine(directory, "center.db"), "CommunityCenterTestsSecret_2026_LongEnough!");
            Client = Factory.CreateClient();
        }

        /// <summary>A farmer who has seen the center with Lewis and, unless told otherwise, can read the notes.</summary>
        public static async Task<World> Start(bool canRead = true)
        {
            var world = new World();
            string name = "center" + Guid.NewGuid().ToString("N")[..6];
            using var register = await world.Client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
            world.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            await world.State();
            await world.Edit((state, progress) =>
            {
                state.GameDay = 6;
                state.BagSize = 12;
                state.InventoryJson = "[]";
                progress.DailyEvents["community_center"] = 5;
                if (canRead) progress.DailyEvents["junimo_language"] = 6;
            });
            return world;
        }

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        public async Task Edit(Action<PlayerState, PlayerProgress> change)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync();
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            change(state, progress);
            state.ProgressJson = JsonSerializer.Serialize(progress);
            await db.SaveChangesAsync();
        }

        public Task Bag(params (int Slot, string Id, int Amount)[] items) => Edit((state, _) =>
            state.InventoryJson = JsonSerializer.Serialize(items.Select(item => new StackEntry
                { Slot = item.Slot, ItemId = item.Id, Amount = item.Amount }).ToList()));

        /// <summary>Stands two tiles below a map tile.</summary>
        public async Task Stand(string map, int x, int y) => (await Client.PostAsJsonAsync("/api/world/presence/sync",
            new WorldPlayerSyncRequest(x + 0.5f, -y - 1.5f, 0, 1, map))).EnsureSuccessStatusCode();

        public Task<HttpResponseMessage> Post(string path, object body) => Client.PostAsJsonAsync("/api/game/" + path, body);

        public async Task<GameSnapshot> Ok(string path, object body)
        {
            using var response = await Post(path, body);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
        }

        public Task<GameSnapshot> Bundle(string action, int bundle, int slot = -1, bool toHand = false) =>
            Ok("bundles/" + action, new BundleRequest(Guid.NewGuid(), bundle, slot, toHand));

        public async Task Refused(string action, int bundle, int slot = -1)
        {
            using var response = await Post("bundles/" + action, new BundleRequest(Guid.NewGuid(), bundle, slot));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        public Task<GameSnapshot> Held(string action, int slot = -1) => Ok("held", new HeldItemRequest(Guid.NewGuid(), action, slot, false, null));

        public async Task<GameSnapshot> Sleep() => await Ok("day/advance", new AdvanceDayRequest(Guid.NewGuid(), (await State()).GameDay + 1));

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    private static BundleStatus Of(GameSnapshot state, int index) =>
        state.Bundles!.Areas.Append(state.Bundles.Missing).Where(area => area != null).SelectMany(area => area!.Bundles).Single(bundle => bundle.Index == index);

    private static (string, int)[] Items(GameSnapshot state) =>
        state.Inventory.OrderBy(stack => stack.Slot).Select(stack => (stack.ItemId, stack.Amount)).ToArray();

    [Fact]
    public async Task EveryBundleAsksForAndGivesThingsThatExist()
    {
        using var world = await World.Start();
        var catalog = world.Factory.Services.GetRequiredService<IItemCatalog>();
        var bundles = (await world.State()).Bundles!.Areas.SelectMany(area => area.Bundles).ToArray();
        Assert.Equal(30, bundles.Length);
        Assert.All(bundles, bundle =>
        {
            Assert.True(catalog.TryGet(bundle.RewardId!, out _), bundle.Name + " -> " + bundle.RewardId);
            Assert.All(bundle.Ingredients, item => Assert.True(
                catalog.TryGet(item.ItemId, out _) || catalog.TryGet(item.ItemId.Replace("object_", "fish_"), out _), bundle.Name + " <- " + item.ItemId));
        });
        // 1.5's River Fish: O 685 30.
        var river = bundles.Single(bundle => bundle.Index == 6);
        Assert.Equal((ObjectItemIds.ForIndex(685), 30), (river.RewardId, river.RewardAmount));
        Assert.True(catalog.TryGet("big_craftable_116", out _));
    }

    [Fact]
    public async Task TheFirstNoteIsUnreadableAndBringsTheWizardsLetter()
    {
        using var world = await World.Start(canRead: false);
        await world.Bag((0, "object_16", 1));
        await world.Stand("CommunityCenter", 40, 10);
        await world.Refused("read", 2);                  // no note in that room yet
        await world.Stand("CommunityCenter", 14, 23);
        var state = await world.Bundle("read", 1);
        Assert.False(state.Bundles!.CanRead);
        Assert.Contains(state.DailyEvents.Completed, stamp => stamp.Key == "junimo_scroll" && stamp.Day == 6);
        await world.Refused("donate", 13, 0);
        await world.Edit((_, progress) => progress.DailyEvents["junimo_language"] = 7);
        Assert.True((await world.Bundle("donate", 13, 0)).Bundles!.CanRead);
    }

    [Fact]
    public async Task NotesAppearAsBundlesAreFinishedAndOnlyWorkWhereTheyHang()
    {
        using var world = await World.Start();
        async Task<int[]> Visible(params int[] complete)
        {
            await world.Edit((_, progress) => progress.BundlesComplete = [.. complete]);
            return (await world.State()).Bundles!.Areas.Where(area => area.NoteVisible).Select(area => area.Area).ToArray();
        }
        Assert.Equal(new[] { 1 }, await Visible());
        Assert.Equal(new[] { 0, 1, 2 }, await Visible(13));
        Assert.Equal(new[] { 0, 1, 2, 3 }, await Visible(13, 14));
        Assert.Equal(new[] { 0, 1, 2, 3, 5 }, await Visible(13, 14, 15));
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, await Visible(13, 14, 15, 16));

        await world.Bag((0, "seeds_parsnip", 1), (1, ObjectItemIds.ForIndex(24), 1));
        await world.Stand("CommunityCenter", 14, 23);
        await world.Refused("donate", 0, 1);             // the Pantry's bundle from the Crafts Room
        await world.Stand("CommunityCenter", 14, 5);
        await world.Refused("donate", 0, 0);
        Assert.True((await world.Bundle("donate", 0, 1)).Bundles!.Areas[0].Bundles[0].Ingredients[0].Done);
        await world.Stand("Town", 14, 5);
        await world.Refused("donate", 0, 0);
    }

    [Fact]
    public async Task AnIngredientIsFilledFromSeveralStacksAndGivenBackWhole()
    {
        using var world = await World.Start();
        await world.Stand("CommunityCenter", 14, 23);
        // Construction: 99 wood twice, 99 stone, 10 hardwood. 60 + 50 wood lie in two stacks.
        await world.Bag((0, "wood", 60), (1, "wood", 50), (2, "stone", 40));
        await world.Held("click", 0);
        var state = await world.Bundle("donate", 17);
        Assert.Null(state.Crafting!.Held);
        Assert.Equal(new BundlePartialStatus(17, 0, 60), state.Bundles!.Partial);
        await world.Refused("donate", 17, 2);            // the slot takes wood now
        state = await world.Bundle("take-one", 17);
        Assert.Equal(59, state.Bundles!.Partial!.Amount);
        Assert.Equal(1, state.Crafting!.Held!.Amount);
        // Closing the page brings everything home.
        state = await world.Bundle("return", 17);
        Assert.Null(state.Bundles!.Partial);
        state = await world.Held("stow");
        Assert.Equal(110, state.Inventory.Where(stack => stack.ItemId == "wood").Sum(stack => stack.Amount));

        await world.Bag((0, "wood", 60), (1, "wood", 50), (2, "stone", 40));
        await world.Bundle("donate", 17, 0);
        state = await world.Bundle("donate", 17, 1);
        Assert.Null(state.Bundles!.Partial);
        Assert.Equal([("wood", 11), ("stone", 40)], Items(state));
        Assert.Equal([true, false, false, false], Of(state, 17).Ingredients.Select(item => item.Done));
        await world.Refused("donate", 17, 2);            // 40 stones will never be 99
        // Asleep with a slot half full: the night gives it back.
        await world.Bag((0, "stone", 60), (1, "stone", 60));
        await world.Bundle("donate", 17, 0);
        Assert.Equal(120, (await world.Sleep()).Inventory.Where(stack => stack.ItemId == "stone").Sum(stack => stack.Amount));
    }

    [Fact]
    public async Task RequestsSentTwiceOrAtOnceTakeAndGiveOnce()
    {
        using var world = await World.Start();
        await world.Stand("CommunityCenter", 14, 23);
        await world.Bag((0, "object_16", 5));
        var twice = new BundleRequest(Guid.NewGuid(), 13, 0);
        await world.Ok("bundles/donate", twice);
        await world.Ok("bundles/donate", twice);
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => world.Post("bundles/donate", new BundleRequest(Guid.NewGuid(), 13, 0))));
        Assert.All(answers, answer => Assert.False(answer.IsSuccessStatusCode));
        Assert.Equal([("object_16", 4)], Items(await world.State()));

        await world.Edit((_, progress) => { progress.BundlesComplete.Add(13); progress.BundleRewardsPending.Add(13); });
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => world.Post("bundles/claim", new BundleRequest(Guid.NewGuid(), 13))));
        Assert.Equal(30, (await world.State()).Inventory.Where(stack => stack.ItemId == ObjectItemIds.ForIndex(495)).Sum(stack => stack.Amount));
    }

    [Fact]
    public async Task RewardsAreTakenOneByOneAtTheNoteOrTheChestOfMissedRewards()
    {
        using var world = await World.Start();
        await world.Edit((_, progress) =>
        {
            foreach (int bundle in new[] { 13, 14, 15, 16, 17, 19 }) progress.BundlesComplete.Add(bundle);
            progress.BundleRewardsPending.AddRange([13, 14]);
            progress.Milestones.Rooms.Add("crafts");
        });
        await world.Stand("Farm", 14, 23);
        await world.Refused("claim", 13);
        await world.Stand("CommunityCenter", 22, 10);
        await world.Refused("claim", 15);
        var state = await world.Bundle("claim", 13);
        Assert.Equal([14], state.Bundles!.PendingRewards);
        Assert.Equal([(ObjectItemIds.ForIndex(495), 30)], Items(state));
        await world.Refused("claim", 13);
        // ItemGrabMenu: with a full bag it stays on the cursor.
        await world.Bag(Enumerable.Range(0, 12).Select(slot => (slot, "big_craftable_13", 1)).ToArray());
        state = await world.Bundle("claim", 14);
        Assert.Equal((ObjectItemIds.ForIndex(496), 30), (state.Crafting!.Held!.ItemId, state.Crafting.Held.Amount));
        Assert.Empty(state.Bundles!.PendingRewards);
    }

    [Fact]
    public async Task TheLastBundleRestoresTheRoomTomorrowAndTheVaultTakesGoldOnce()
    {
        using var world = await World.Start();
        await world.Edit((state, progress) =>
        {
            state.Money = 27_000;
            foreach (int bundle in new[] { 13, 14, 15, 23, 24, 25 }) progress.BundlesComplete.Add(bundle);
        });
        await world.Stand("CommunityCenter", 55, 6);
        await world.Refused("donate", 26, 0);
        var state = await world.Bundle("purchase", 26);
        Assert.Equal(2_000, state.Money);
        await world.Refused("purchase", 26);
        var vault = state.Milestones.Rooms.Single(room => room.Id == "vault");
        Assert.True(vault is { Done: true, RewardArrived: false });
        Assert.False(state.Bundles!.Areas[4].NoteVisible);
        state = await world.Sleep();
        Assert.Equal(("bus", false), (state.NightEvent!.Scene, state.NightEvent.Joja));
        Assert.Contains("cc_Bus", state.Dialogue!.Topics);
    }

    [Fact]
    public async Task LightningOpensTheAbandonedMartWhoseBundleBringsTheTheater()
    {
        using var world = await World.Start();
        await world.Edit((_, progress) =>
        {
            foreach (string room in new[] { "pantry", "crafts", "fish", "boiler", "vault", "bulletin" })
            {
                progress.Milestones.Rooms.Add(room);
                // Finished long ago: undated, they would count as finished on the first morning, and after a
                // storm in the first night the greenhouse's scene would come before the theater's.
                progress.Milestones.RoomDays[room] = 0;
            }
            progress.Milestones.Seen.Add("community_opening");
        });
        GameSnapshot state = await world.State();
        Assert.Null(state.Bundles!.Missing);
        for (int night = 0; night < 60 && state.Bundles!.Missing == null; night++)
        {
            state = await world.Sleep();
            Assert.Equal(state.Bundles!.Missing != null, state.NightEvent?.Scene == "lightning" && state.NightEvent.Day == state.GameDay);
        }
        Assert.True(state.Bundles!.Missing!.NoteVisible);
        await world.Stand("AbandonedJojaMart", 8, 8);
        Assert.Contains("hasSeenAbandonedJunimoNote", (await world.Bundle("read", 6)).Milestones.Seen);
        await world.Bag((0, "object_348@1", 1), (1, "object_807", 1), (2, "object_74", 1), (3, "object_454@2", 5), (4, "object_795@1", 1), (5, "object_795@2", 1));
        Assert.Equal(5, Of(state, 36).Required);
        await world.Refused("donate", 36, 4);            // gold quality or better
        foreach (int slot in new[] { 0, 1, 2, 3, 5 }) state = await world.Bundle("donate", 36, slot);
        Assert.True(Of(state, 36).Complete);
        Assert.Contains("ccMovieTheater", state.Milestones.MailForTomorrow!);
        state = await world.Sleep();
        Assert.Equal(("theater", false), (state.NightEvent!.Scene, state.NightEvent.Joja));
        Assert.Contains("movieTheater", state.Dialogue!.Topics);
        Assert.Empty(state.Milestones.MailForTomorrow!);
    }

    [Fact]
    public async Task RobinBuildsPamsHouseThenTheShortcuts()
    {
        using var world = await World.Start();
        async Task<HttpResponseMessage> Order() => await world.Post("robin/upgrade-town", new BackpackRequest(Guid.NewGuid()));
        await world.Edit((state, progress) =>
        {
            state.Money = 900_000;
            progress.HouseLevelBase = 3;
            foreach (string room in new[] { "pantry", "crafts", "fish", "boiler", "vault" }) progress.Milestones.Rooms.Add(room);
            progress.MetNpcs.Add("Pam");
        });
        await world.Bag((0, "wood", 999));
        await world.Stand("ScienceHouse", 8, 18);
        Assert.False((await Order()).IsSuccessStatusCode); // the center is not complete
        await world.Edit((_, progress) => progress.Milestones.Rooms.Add("bulletin"));
        await world.Stand("Town", 8, 18);
        Assert.False((await Order()).IsSuccessStatusCode);
        await world.Stand("ScienceHouse", 8, 18);
        (await Order()).EnsureSuccessStatusCode();
        var state = await world.State();
        Assert.Equal((400_000, 9), (state.Money, state.Milestones.CommunityUpgradeDay));
        Assert.Equal([("wood", 49)], Items(state));
        Assert.False((await Order()).IsSuccessStatusCode);
        await world.Sleep();
        Assert.DoesNotContain("pamHouseUpgrade", (await world.Sleep()).Milestones.Seen);
        state = await world.Sleep();
        Assert.Contains("pamHouseUpgrade", state.Milestones.Seen);
        // 500 of them are the Bulletin Board's thank-you.
        Assert.InRange(state.Milestones.Friends.Single(friend => friend.Npc == "Pam").Points, 1490, 1510);

        await world.Stand("ScienceHouse", 8, 18);
        (await Order()).EnsureSuccessStatusCode();
        for (int day = 0; day < 3; day++) state = await world.Sleep();
        Assert.Equal(100_000 - 300, state.Money);        // two weeks' rent on day 15
        Assert.Contains("communityUpgradeShortcuts", state.Milestones.Seen);
        await world.Stand("ScienceHouse", 8, 18);
        Assert.False((await Order()).IsSuccessStatusCode);
    }
}
