using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Parity of friendship with NPC.tryToReceiveActiveObject / receiveGift / checkAction and
/// Farmer.changeFriendship / resetFriendshipsForNewDay / updateFriendshipGifts (1.5).
/// </summary>
[Collection("Database")]
public sealed class FriendshipParityTests
{
    private static ItemDefinition Item(string id, string category = "Object") => new(id, 999, 0, 0) { Category = category };

    [Fact]
    public void PointsStopOneShortOfTheNextHeartAndFadeWithoutATalk()
    {
        // (Utility.GetMaximumHeartsForCharacter + 1) * 250 - 1.
        Assert.Equal(2249, NpcFriendshipRules.Change(2240, 80, "Abigail", dating: false));
        Assert.Equal(2749, NpcFriendshipRules.Change(2740, 80, "Abigail", dating: true));
        Assert.Equal(2749, NpcFriendshipRules.Change(2740, 80, "Robin", dating: false));
        Assert.Equal(0, NpcFriendshipRules.Change(10, -40, "Robin", dating: false));

        Assert.Equal(98, NpcFriendshipRules.AfterSilentDay(100, "Robin", false));
        Assert.Equal(0, NpcFriendshipRules.AfterSilentDay(1, "Robin", false));
        Assert.Equal(2497, NpcFriendshipRules.AfterSilentDay(2499, "Robin", false));
        Assert.Equal(2500, NpcFriendshipRules.AfterSilentDay(2500, "Robin", false));
        // A bachelorette keeps her 8 hearts; dated, she loses 8 + 2 until 10 hearts.
        Assert.Equal(1997, NpcFriendshipRules.AfterSilentDay(1999, "Abigail", false));
        Assert.Equal(2000, NpcFriendshipRules.AfterSilentDay(2000, "Abigail", false));
        Assert.Equal(1990, NpcFriendshipRules.AfterSilentDay(2000, "Abigail", true));
        Assert.Equal(2500, NpcFriendshipRules.AfterSilentDay(2500, "Abigail", true));
    }

    [Fact]
    public void GiftsFollowReceiveGift()
    {
        // The Winter Star's x5 is inside the rounding: (int)(45 * 5 * 1.1), not 49 * 5.
        Assert.Equal(247, NpcGiftTastes.React("Sebastian", Item("object_80@1"), 25, 5f).Points);
        Assert.Equal(49, NpcGiftTastes.React("Sebastian", Item("object_80@1"), 25).Points);
        // A birthday replaces the multiplier: winter 10 for Sebastian.
        Assert.Equal(360, NpcGiftTastes.React("Sebastian", Item("object_80"), 3 * 28 + 10, 5f).Points);

        // A liked gift gets the happy portrait too, a disliked one the sad one; only love and hate show an emote.
        var like = NpcGiftTastes.React("Sebastian", Item("object_80"), 1);
        Assert.EndsWith("$h", like.Line);
        Assert.DoesNotContain("$h$h", NpcGiftTastes.React("Abigail", Item("object_72"), 1).Line);
        Assert.Equal((0, 20, 12), (like.Emote, NpcGiftTastes.React("Abigail", Item("object_72"), 1).Emote,
            NpcGiftTastes.React("Abigail", Item("object_330"), 1).Emote));
        Assert.EndsWith("$s", NpcGiftTastes.React("Abigail", Item("object_96"), 1).Line);

        // Krobus says nothing on Fridays.
        Assert.Equal("...$h", NpcGiftTastes.React("Krobus", Item("object_72"), 5).Line);
        Assert.NotEqual("...$h", NpcGiftTastes.React("Krobus", Item("object_72"), 6).Line);

        // Object.canBeGivenAsGift: seeds are objects; rings, the Horse Flute and equipment are not given.
        Assert.True(NpcGiftTastes.CanBeGiven(Item("seeds_parsnip", "Seeds")));
        Assert.False(NpcGiftTastes.CanBeGiven(Item("object_517")));
        Assert.False(NpcGiftTastes.CanBeGiven(Item("object_911")));
        Assert.False(NpcGiftTastes.CanBeGiven(Item("weapon_0", "Weapon")));
        Assert.False(NpcGiftTastes.CanBeGiven(Item("hat_1", "Hat")));

        Assert.Equal("Eoma ool", NpcFriendshipRules.ToDwarvish("Cảmơ ây"));
    }

    private sealed class World : IDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "doan-friends-" + Guid.NewGuid().ToString("N"));
        public WebApplicationFactory<Program> Factory { get; }
        public HttpClient Client { get; }
        public Guid UserId { get; private set; }

        public World()
        {
            Directory.CreateDirectory(directory);
            Factory = DatabaseTestServer.Create(Path.Combine(directory, "friends.db"), "FriendshipParitySecret_2026_LongEnoughToSign");
            Client = Factory.CreateClient();
        }

        public async Task<World> SignIn()
        {
            using var registration = await Client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("friendly", "friendly@example.com", "Password123!", "Password123!"));
            registration.EnsureSuccessStatusCode();
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await Client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using var scope = Factory.Services.CreateScope();
            UserId = (await scope.ServiceProvider.GetRequiredService<GameDb>().Users.SingleAsync(u => u.Username == "friendly")).Id;
            return this;
        }

        /// <summary>Sets the day, friendship points and the bag (slot 0 up).</summary>
        public async Task Set(int day, (string Npc, int Points)[] friends, params (string Item, int Amount)[] bag)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync(s => s.UserId == UserId);
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            state.GameDay = day;
            state.InventoryJson = JsonSerializer.Serialize(bag.Select((entry, slot) => new { Slot = slot, ItemId = entry.Item, entry.Amount }));
            foreach (var (npc, points) in friends)
            {
                var row = await db.NpcFriendships.SingleOrDefaultAsync(f => f.UserId == UserId && f.NpcName == npc);
                if (row == null) db.NpcFriendships.Add(row = new NpcFriendship { UserId = UserId, NpcName = npc });
                row.Points = points;
                progress.FriendshipPoints[npc] = points;
            }
            state.ProgressJson = JsonSerializer.Serialize(progress);
            state.Version++;
            await db.SaveChangesAsync();
        }

        public async Task<NpcFriendshipDto?> Friend(string npc) =>
            (await Client.GetFromJsonAsync<NpcFriendshipListResponse>("/api/game/npc/friendships"))!.Friends
            .SingleOrDefault(friend => friend.NpcName == npc);

        public async Task<GameSnapshot> Ok<T>(string route, T body)
        {
            using var response = await Client.PostAsJsonAsync(route, body);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
        }

        public async Task Refused<T>(string route, T body, string because = "")
        {
            using var response = await Client.PostAsJsonAsync(route, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains(because, (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateObject().First().Value.GetString());
        }

        public Task<GameSnapshot> Sleep(int day) => Ok("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), day));
        public Task<GameSnapshot> Talk(string npc) => Ok("/api/game/npc/talk", new NpcTalkRequest(Guid.NewGuid(), npc));
        public static NpcGiftRequest Gift(string npc, int slot, string item) => new(Guid.NewGuid(), npc, slot, item);

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    private const string GiftRoute = "/api/game/npc/gift";

    [Fact]
    public async Task TalkingCountsOnceADayAndSilenceCostsTwo()
    {
        using var world = await new World().SignIn();
        await world.Set(2, [("Robin", 300), ("Abigail", 2000), ("Lewis", 100)]);
        await world.Talk("Robin");
        await world.Talk("Robin");
        Assert.Equal((320, true), ((await world.Friend("Robin"))!.Points, (await world.Friend("Robin"))!.TalkedToday));
        await world.Sleep(3);
        var robin = (await world.Friend("Robin"))!;
        Assert.Equal((320, false), (robin.Points, robin.TalkedToday));
        Assert.Equal(98, (await world.Friend("Lewis"))!.Points);
        Assert.Equal(2000, (await world.Friend("Abigail"))!.Points);
        await world.Sleep(4);
        Assert.Equal(318, (await world.Friend("Robin"))!.Points);

        // Krobus introduces himself first; the next chat counts. The Dwarf is met, but his good will
        // needs his language.
        await world.Talk("Krobus");
        Assert.Equal(0, (await world.Friend("Krobus"))!.Points);
        await world.Talk("Krobus");
        Assert.Equal(20, (await world.Friend("Krobus"))!.Points);
        await world.Talk("Dwarf");
        Assert.Equal((0, true), ((await world.Friend("Dwarf"))!.Points, (await world.Friend("Dwarf"))!.TalkedToday));

        // NPC.getHitByPlayer; strangers are not upset.
        await world.Ok("/api/game/npc/hit", new NpcTalkRequest(Guid.NewGuid(), "Robin"));
        Assert.Equal(288, (await world.Friend("Robin"))!.Points);
        await world.Ok("/api/game/npc/hit", new NpcTalkRequest(Guid.NewGuid(), "Marnie"));
        Assert.Null(await world.Friend("Marnie"));
    }

    [Fact]
    public async Task OneGiftADayTwoAWeekAndAlwaysOneOnABirthday()
    {
        using var world = await new World().SignIn();
        // Sebastian's birthday is winter 10, a Wednesday: gifts on Monday and Tuesday fill his week.
        int birthday = 3 * 28 + 10;
        await world.Set(birthday - 2, [("Sebastian", 0)], ("object_80", 10), ("object_517", 1), ("object_897", 1), ("object_71", 1));
        var gift = await world.Ok(GiftRoute, World.Gift("Sebastian", 0, "object_80"));
        Assert.Equal(("gift", 45), (gift.GiftReaction!.Kind, gift.GiftReaction.Points));
        Assert.Equal(9, gift.Inventory.Single(stack => stack.Slot == 0).Amount);
        await world.Refused(GiftRoute, World.Gift("Sebastian", 0, "object_80"), "Hôm nay");
        await world.Refused(GiftRoute, World.Gift("Robin", 1, "object_517"));
        await world.Refused(GiftRoute, World.Gift("Robin", 2, "object_897"), "không hứng thú");
        await world.Refused(GiftRoute, World.Gift("Robin", 3, "object_71"));
        await world.Sleep(birthday - 1);
        await world.Ok(GiftRoute, World.Gift("Sebastian", 0, "object_80"));
        Assert.Equal(88, (await world.Friend("Sebastian"))!.Points);
        await world.Sleep(birthday);
        var party = await world.Ok(GiftRoute, World.Gift("Sebastian", 0, "object_80"));
        Assert.True(party.GiftReaction!.Birthday);
        Assert.Equal(86 + 360, (await world.Friend("Sebastian"))!.Points);
        await world.Sleep(birthday + 1);
        await world.Refused(GiftRoute, World.Gift("Sebastian", 0, "object_80"), "tuần này");

        // The Dwarf takes the gift but answers in Dwarvish and gains nothing before the translation guide.
        var dwarf = await world.Ok(GiftRoute, World.Gift("Dwarf", 0, "object_80"));
        Assert.Equal(0, (await world.Friend("Dwarf"))!.Points);
        Assert.All(dwarf.GiftReaction!.Line, letter => Assert.True(letter < 128));
    }

    [Fact]
    public async Task ABouquetStartsDatingAndAWiltedOneEndsIt()
    {
        using var world = await new World().SignIn();
        await world.Set(2, [("Abigail", 900), ("Robin", 2600)], ("object_458", 5), ("object_277", 2), ("object_460", 1));
        var early = await world.Ok(GiftRoute, World.Gift("Abigail", 0, "object_458"));
        Assert.Equal("answer", early.GiftReaction!.Kind);
        Assert.Equal(5, early.Inventory.Single(stack => stack.Slot == 0).Amount);
        await world.Refused(GiftRoute, World.Gift("Abigail", 1, "object_277"));

        await world.Set(2, [("Abigail", 2240)], ("object_458", 5), ("object_277", 2), ("object_460", 1));
        var yes = await world.Ok(GiftRoute, World.Gift("Abigail", 0, "object_458"));
        Assert.Equal(20, yes.GiftReaction!.Emote);
        Assert.Equal(4, yes.Inventory.Single(stack => stack.Slot == 0).Amount);
        var abigail = (await world.Friend("Abigail"))!;
        // Dating lifts the 8-heart ceiling, and a bouquet is not one of the week's gifts.
        Assert.Equal((2265, true, 0), (abigail.Points, abigail.Dating, abigail.GiftsThisWeek));
        await world.Refused(GiftRoute, World.Gift("Abigail", 0, "object_458"), "hẹn hò");

        // The Mermaid's Pendant under 10 hearts: -20, then -50 each time, and it is not taken.
        await world.Ok(GiftRoute, World.Gift("Abigail", 2, "object_460"));
        Assert.Equal(2245, (await world.Friend("Abigail"))!.Points);
        var again = await world.Ok(GiftRoute, World.Gift("Abigail", 2, "object_460"));
        Assert.Equal(2195, (await world.Friend("Abigail"))!.Points);
        Assert.Contains(again.Inventory, stack => stack.ItemId == "object_460");

        await world.Sleep(3);
        Assert.Equal(2185, (await world.Friend("Abigail"))!.Points);

        var ended = await world.Ok(GiftRoute, World.Gift("Abigail", 1, "object_277"));
        Assert.Equal(28, ended.GiftReaction!.Emote);
        abigail = (await world.Friend("Abigail"))!;
        Assert.Equal((1250, false), (abigail.Points, abigail.Dating));
    }
}
