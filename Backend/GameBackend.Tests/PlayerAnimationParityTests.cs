using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity module 23 (player rendering and animation): what others see of a farmer, emotes and bad food.</summary>
[Collection("Database")]
public sealed class PlayerAnimationParityTests
{
    private static async Task<(HttpClient Client, Guid UserId)> SignIn(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        string name = "anim_" + Guid.NewGuid().ToString("N")[..8];
        var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
        registration.EnsureSuccessStatusCode();
        var account = await registration.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            account.GetProperty("token").GetString());
        await client.GetFromJsonAsync<JsonElement>("/api/game/state");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        return (client, await db.Users.Where(u => u.Username == name).Select(u => u.Id).SingleAsync());
    }

    private static async Task Run(Func<WebApplicationFactory<Program>, Task> test)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-animation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "game.db"),
                "PlayerAnimationParitySecret_2026_LongEnough!!");
            await test(factory);
        }
        finally { try { Directory.Delete(directory, true); } catch (IOException) { } }
    }

    private static readonly WorldPlayerSyncRequest Here = new(10.5f, -10.5f, 0, -1, "Town");

    private static Task<HttpResponseMessage> Sync(HttpClient client, WorldPlayerSyncRequest body) =>
        client.PostAsJsonAsync("/api/world/presence/sync", body);

    private static async Task<JsonElement> Seen(HttpClient watcher, Guid other)
    {
        using var answer = await Sync(watcher, Here);
        Assert.True(answer.IsSuccessStatusCode, await answer.Content.ReadAsStringAsync());
        return (await answer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("players").EnumerateArray()
            .Single(player => player.GetProperty("userId").GetGuid() == other);
    }

    [Fact]
    public Task OthersSeeTheFarmersClothesPoseAndPace() => Run(async factory =>
    {
        var (actor, actorId) = await SignIn(factory);
        var (watcher, _) = await SignIn(factory);
        using (var sent = await Sync(actor, Here with
               {
                   Hat = "hat_5", Boots = "boot_504", RodLevel = 3, Pose = "Fishing.Waiting", PoseX = 12.5f, PoseY = -9f,
                   Walking = true, Slowed = true
               }))
            Assert.True(sent.IsSuccessStatusCode, await sent.Content.ReadAsStringAsync());
        var seen = await Seen(watcher, actorId);
        Assert.Equal(("hat_5", "boot_504", 3, "Fishing.Waiting"), (seen.GetProperty("hat").GetString(),
            seen.GetProperty("boots").GetString(), seen.GetProperty("rodLevel").GetInt32(), seen.GetProperty("pose").GetString()));
        Assert.Equal((12.5f, -9f, true, true), (seen.GetProperty("poseX").GetSingle(), seen.GetProperty("poseY").GetSingle(),
            seen.GetProperty("walking").GetBoolean(), seen.GetProperty("slowed").GetBoolean()));

        foreach (var bad in new[]
                 {
                     Here with { Hat = "object_24" }, Here with { Boots = "boot 504<" }, Here with { RodLevel = 4 },
                     Here with { Pose = "Tool;66" }, Here with { Pose = new string('a', 41) }, Here with { PoseX = 20_000f }
                 })
        {
            using var refused = await Sync(actor, bad);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }
    });

    [Fact]
    public Task AnEmoteReachesTheOthersOnceEveryHalfSecond() => Run(async factory =>
    {
        var (actor, actorId) = await SignIn(factory);
        var (watcher, _) = await SignIn(factory);
        WorldPlayerSyncRequest Emote(int sequence, string name) =>
            Here with { ActionSeq = sequence, ActionName = "Emote", ActionItemId = name };
        async Task<(int, string?)> Shown()
        {
            var seen = await Seen(watcher, actorId);
            return (seen.GetProperty("actionSeq").GetInt32(), seen.GetProperty("actionItemId").GetString());
        }

        using (var unknown = await Sync(actor, Emote(1, "dance"))) Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        using (var nameless = await Sync(actor, Emote(1, ""))) Assert.Equal(HttpStatusCode.BadRequest, nameless.StatusCode);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        (await Sync(actor, Emote(1, "happy"))).EnsureSuccessStatusCode();
        Assert.Equal((1, "happy"), await Shown());
        (await Sync(actor, Emote(2, "taunt"))).EnsureSuccessStatusCode();
        // Too soon after the last one (unless this machine took half a second for two calls).
        var second = await Shown();
        if (clock.ElapsedMilliseconds < 450) Assert.Equal((1, "happy"), second);
        await Task.Delay(550);
        (await Sync(actor, Emote(2, "taunt"))).EnsureSuccessStatusCode();
        Assert.Equal((2, "taunt"), await Shown());
        // Anything else the farmer does is not held back.
        (await Sync(actor, Here with { ActionSeq = 3, ActionName = "Tool" })).EnsureSuccessStatusCode();
        Assert.Equal((3, null), await Shown());
    });

    [Fact]
    public void TheEmotesAreTheOriginals()
    {
        Assert.Equal(22, FarmerEmotes.All.Distinct().Count());
        Assert.All(FarmerEmotes.Favorites, name => Assert.True(FarmerEmotes.Exists(name)));
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        WorldPlayerPresence At(int ms, int sequence, string action, string? item) =>
            new(Guid.Empty, "", "", 0, 0, 0, 0, "Town", null, start.AddMilliseconds(ms))
                { ActionSeq = sequence, ActionName = action, ActionItemId = item };
        var first = FarmerEmotes.Limit(At(0, 1, "Emote", "happy"), null) with { LastEmoteUtc = start };
        var held = FarmerEmotes.Limit(At(499, 2, "Emote", "sad"), first);
        Assert.Equal((1, "happy"), (held.ActionSeq, held.ActionItemId));
        Assert.Equal((2, "sad"), FarmerEmotes.Limit(At(500, 2, "Emote", "sad"), held) is var due ? (due.ActionSeq, due.ActionItemId) : default);
    }

    [Fact]
    public Task TheEmoteMenusEightPlacesAreKept() => Run(async factory =>
    {
        var (client, _) = await SignIn(factory);
        string[] start = ["question", "heart", "yes", "happy", "pause", "sad", "no", "angry"];
        Assert.Equal(start, (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.EmoteFavorites);
        Task<HttpResponseMessage> Put(int index, string? emote) =>
            client.PostAsJsonAsync("/api/game/emotes/favorite", new EmoteFavoriteRequest(Guid.NewGuid(), index, emote));
        using (var put = await Put(3, "jar")) Assert.True(put.IsSuccessStatusCode, await put.Content.ReadAsStringAsync());
        start[3] = "jar";
        Assert.Equal(start, (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.EmoteFavorites);
        foreach (var (index, emote) in new (int, string?)[] { (8, "jar"), (-1, "jar"), (0, "dance"), (0, null) })
        {
            using var refused = await Put(index, emote);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }
        using var anonymous = await factory.CreateClient().PostAsJsonAsync("/api/game/emotes/favorite",
            new EmoteFavoriteRequest(Guid.NewGuid(), 0, "jar"));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    });

    [Theory]
    // Object.performUseAction asks to eat anything whose edibility is not -300: a red mushroom (-20), sap (-1), a void
    // egg (-15), a pufferfish (-40). Wood (-300) and a hoe are not food.
    [InlineData("object_420", true)]
    [InlineData("object_92", true)]
    [InlineData("object_305", true)]
    [InlineData("fish_128", true)]
    [InlineData("object_388", false)]
    [InlineData("tool_Hoe", false)]
    public Task BadFoodIsEatenToo(string itemId, bool eaten) => Run(async factory =>
    {
        var (client, userId) = await SignIn(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync(s => s.UserId == userId);
            state.InventoryJson = JsonSerializer.Serialize(new[] { new StackEntry { Slot = 0, ItemId = itemId, Amount = 2 } });
            await db.SaveChangesAsync();
        }
        using var answer = await client.PostAsJsonAsync("/api/game/consume", new ConsumeFoodRequest(Guid.NewGuid(), 0, itemId));
        Assert.Equal(eaten ? HttpStatusCode.OK : HttpStatusCode.BadRequest, answer.StatusCode);
        if (eaten) Assert.Equal(1, (await answer.Content.ReadFromJsonAsync<GameSnapshot>())!.Inventory.Single(s => s.Slot == 0).Amount);
    });
}
