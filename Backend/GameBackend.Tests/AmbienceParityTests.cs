using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Parity module 28 (critters, weather visuals, lighting): what the server tells and keeps for them.</summary>
[Collection("Database")]
public sealed class AmbienceParityTests
{
    private static async Task<(HttpClient Client, Guid UserId)> SignIn(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        string name = "amb_" + Guid.NewGuid().ToString("N")[..8];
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
        string directory = Path.Combine(Path.GetTempPath(), "doan-ambience-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "game.db"),
                "AmbienceParitySecret_2026_LongEnough!!");
            await test(factory);
        }
        finally { try { Directory.Delete(directory, true); } catch (IOException) { } }
    }

    private static readonly WorldPlayerSyncRequest Here = new(10.5f, -10.5f, 0, -1, "Town");

    private static Task<HttpResponseMessage> Sync(HttpClient client, WorldPlayerSyncRequest body) =>
        client.PostAsJsonAsync("/api/world/presence/sync", body);

    private static async Task SetDay(WebApplicationFactory<Program> factory, Guid userId, int day, Action<PlayerProgress>? change = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDb>();
        var state = await db.PlayerStates.SingleAsync(s => s.UserId == userId);
        var progress = PlayerProgress.FromJson(state.ProgressJson);
        change?.Invoke(progress);
        state.GameDay = day;
        state.ProgressJson = JsonSerializer.Serialize(progress);
        await db.SaveChangesAsync();
    }

    [Fact]
    public Task OthersSeeTheLightOfARing() => Run(async factory =>
    {
        var (actor, actorId) = await SignIn(factory);
        var (watcher, _) = await SignIn(factory);
        using (var sent = await Sync(actor, Here with { LeftRing = "ring_517", RightRing = "ring_527" }))
            Assert.True(sent.IsSuccessStatusCode, await sent.Content.ReadAsStringAsync());
        using var answer = await Sync(watcher, Here);
        var seen = (await answer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("players").EnumerateArray()
            .Single(player => player.GetProperty("userId").GetGuid() == actorId);
        Assert.Equal(("ring_517", "ring_527"), (seen.GetProperty("leftRing").GetString(), seen.GetProperty("rightRing").GetString()));
        using var refused = await Sync(actor, Here with { LeftRing = "ring 517<" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    });

    [Fact]
    public Task ABrazierIsPutOutAndLitAgain() => Run(async factory =>
    {
        var (client, userId) = await SignIn(factory);
        var brazier = new PlacedObject(Guid.NewGuid(), "big_craftable_143", "Farm", 60, 20);
        await SetDay(factory, userId, 2, progress => progress.PlacedObjects.Add(brazier));
        using (var presence = await Sync(client, Here with { X = 60.5f, Y = -21.5f, Location = "Farm" }))
            presence.EnsureSuccessStatusCode();
        foreach (bool open in new[] { true, false })
        {
            using var answer = await client.PostAsJsonAsync("/api/game/objects/toggle",
                new ObjectActionRequest(Guid.NewGuid(), brazier.Id.ToString(), null, 600, "Farm", 60, 20));
            string text = await answer.Content.ReadAsStringAsync();
            Assert.True(answer.IsSuccessStatusCode, text);
            Assert.Equal(open, JsonDocument.Parse(text).RootElement.GetProperty("placedObjects").EnumerateArray()
                .Single(placed => placed.GetProperty("id").GetGuid() == brazier.Id).GetProperty("open").GetBoolean());
        }
    });

    [Fact]
    public void TheTrainComesOneDayInFiveBetweenNineAndSix()
    {
        var user = Guid.Parse("5a0a4a3e-2f60-4c5b-9d4c-1f2f3a4b5c6d");
        Assert.All(Enumerable.Range(1, 31), day => Assert.Null(GameStateEndpoints.TrainOf(user, day)));
        var trains = Enumerable.Range(32, 4000).Select(day => GameStateEndpoints.TrainOf(user, day)).OfType<TrainToday>().ToList();
        // A fifth, less the four in ten whose time is past the hour's sixtieth minute.
        Assert.InRange(trains.Count, 380, 580);
        Assert.All(trains, train =>
        {
            Assert.InRange(train.Time, 900, 1750);
            Assert.InRange(train.Time % 100, 0, 50);
            Assert.InRange(train.Cars.Length / 9, 8, 48);
            Assert.Equal(3, train.Cars[0]);
        });
        Assert.Equal(trains[0].Cars, GameStateEndpoints.TrainOf(user, Enumerable.Range(32, 4000)
            .First(day => GameStateEndpoints.TrainOf(user, day) != null))!.Cars);
    }

    [Fact]
    public Task ATrainLosesNoMoreThanItsLoad() => Run(async factory =>
    {
        var (client, userId) = await SignIn(factory);
        int day = Enumerable.Range(32, 2000).First(d => GameStateEndpoints.TrainOf(userId, d) is { Type: 0 } t && Enumerable.Range(1, t.Cars.Length / 9 - 1).Any(i => t.Cars[i * 9] == 1 && (t.Cars[i * 9 + 5] is 0 or 2 or 6)));
        var train = GameStateEndpoints.TrainOf(userId, day)!;
        int car = Enumerable.Range(1, train.Cars.Length / 9 - 1).First(i => train.Cars[i * 9] == 1 && (train.Cars[i * 9 + 5] is 0 or 2 or 6));
        int load = train.Cars[car * 9 + 6];
        await SetDay(factory, userId, day);
        async Task<HttpResponseMessage> Lose(int count, int x = 30) => await client.PostAsJsonAsync("/api/game/train/drops",
            new TrainDropsRequest(Guid.NewGuid(), Enumerable.Repeat(new TrainDrop(car, x), count).ToArray()));

        using (var away = await Lose(1)) Assert.False(away.IsSuccessStatusCode);
        using (var presence = await Sync(client, Here with { Location = "Railroad", X = 30.5f, Y = -47.5f }))
            presence.EnsureSuccessStatusCode();
        using (var off = await Lose(1, 70)) Assert.False(off.IsSuccessStatusCode);
        using var lost = await Lose(20);
        string text = await lost.Content.ReadAsStringAsync();
        Assert.True(lost.IsSuccessStatusCode, text);
        int fallen = JsonDocument.Parse(text).RootElement.GetProperty("fruitTreeDrops").EnumerateArray()
            .Where(drop => drop.GetProperty("location").GetString() == "Railroad" && drop.GetProperty("itemId").GetString() != "boot_806")
            .Sum(drop => drop.GetProperty("amount").GetInt32());
        Assert.Equal(load, fallen);
    });

    [Fact]
    public Task AStormTellsItsStrikesAndTheRodTheyTake() => Run(async factory =>
    {
        var (client, userId) = await SignIn(factory);
        int storm = Enumerable.Range(1, 2000).First(day => DailyEvents.FarmWeather.ForDay(day, userId,
            GameStateEndpoints.EventCalendar.Value) == DailyEvents.FarmWeather.Storm);
        var rod = new PlacedObject(Guid.NewGuid(), "big_craftable_9", "Farm", 61, 21);
        await SetDay(factory, userId, storm, progress => progress.PlacedObjects.Add(rod));
        async Task<List<(int Time, int X, int Y)>> Strikes() =>
            (await client.GetFromJsonAsync<JsonElement>("/api/game/state")).GetProperty("lightningStrikes").EnumerateArray()
            .Select(strike => (strike.GetProperty("time").GetInt32(), strike.GetProperty("x").GetInt32(), strike.GetProperty("y").GetInt32())).ToList();
        var strikes = await Strikes();
        Assert.All(strikes, strike => Assert.InRange(strike.Time, 610, 2350));
        // One rod holds one battery: the first strike takes it, the others find none empty.
        if (strikes.Count > 0) Assert.Equal((61, 21), (strikes[0].X, strikes[0].Y));
        Assert.All(strikes.Skip(1), strike => Assert.Equal(-1, strike.X));
        Assert.Equal(strikes, await Strikes());
        await SetDay(factory, userId, 1);
        Assert.Empty(await Strikes());
    });
}
