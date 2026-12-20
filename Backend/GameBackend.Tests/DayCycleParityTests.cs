using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DailyEvents;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Module 18: passing out, the bedtime, the order of the night, weather and luck.</summary>
[Collection("Database")]
public sealed class DayCycleParityTests
{
    private static readonly string[] Rooms =
        ["pantry", "crafts", "fish", "boiler", "vault", "bulletin"];

    private sealed class World : IDisposable
    {
        public required string Directory { get; init; }
        public required WebApplicationFactory<Program> Factory { get; init; }
        public required HttpClient Client { get; init; }
        public required Guid UserId { get; init; }

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
            SqliteConnection.ClearAllPools();
            try { System.IO.Directory.Delete(Directory, true); } catch { }
        }

        public async Task Edit(Action<PlayerState, PlayerProgress> change)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync(item => item.UserId == UserId);
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            change(state, progress);
            state.ProgressJson = JsonSerializer.Serialize(progress);
            await db.SaveChangesAsync();
        }

        public async Task<PlayerProgress> Progress()
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            return PlayerProgress.FromJson((await db.PlayerStates.AsNoTracking().SingleAsync(item => item.UserId == UserId)).ProgressJson);
        }

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        public Task<HttpResponseMessage> TryAdvance(int day, string? at = null, int bedTime = 0, Guid? id = null) =>
            Client.PostAsJsonAsync("/api/game/day/advance", new AdvanceDayRequest(id ?? Guid.NewGuid(), day, at, bedTime));

        public async Task<GameSnapshot> Advance(int day, string? at = null, int bedTime = 0, Guid? id = null)
        {
            using var response = await TryAdvance(day, at, bedTime, id);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
        }

        public async Task StandAt(string location) =>
            (await Client.PostAsJsonAsync("/api/world/presence/sync", new WorldPlayerSyncRequest(5f, -5f, 0, 1, location)))
                .EnsureSuccessStatusCode();
    }

    private static async Task<World> Start(string name, params (string Key, string Value)[] settings)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-day-parity-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "day.db"), "DayCycleParityTestsSecret_2026_LongEnoughToSign",
            builder => { foreach (var (key, value) in settings) builder.UseSetting(key, value); });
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
        return new World { Directory = directory, Factory = factory, Client = client, UserId = userId };
    }

    // ── Passing out ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task PassingOutCostsATenthAndBringsALetter()
    {
        using var world = await Start("passout_fee");
        await world.Edit((state, _) => state.Money = 2_345);
        var morning = await world.Advance(2, "Town", 2600);
        Assert.Equal(2_345 - 234, morning.Money);
        var letter = Assert.Single(morning.PassOutLetters);
        Assert.Equal((2, 234L), (letter.Day, letter.GoldLost));
        Assert.Contains(letter.Mail, new[] { "passedOut1", "passedOut2", "passedOut3" });

        // The letter waits in the mailbox until it is read, once.
        Assert.Single((await world.Advance(3)).PassOutLetters);
        var read = new ReadPassOutLetterRequest(Guid.NewGuid(), 2);
        using var opened = await world.Client.PostAsJsonAsync("/api/game/passout-letter", read);
        opened.EnsureSuccessStatusCode();
        Assert.Empty((await opened.Content.ReadFromJsonAsync<GameSnapshot>())!.PassOutLetters);
        using var again = await world.Client.PostAsJsonAsync("/api/game/passout-letter", read with { RequestId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);

        // At most 1000g; nothing in the farmhouse or its cellar; nine gold are not worth a bill.
        await world.Edit((state, _) => state.Money = 50_000);
        Assert.Equal(49_000, (await world.Advance(4, "Desert", 2600)).Money);
        foreach (string home in new[] { "FarmHouse", "Cellar" })
        {
            int day = (await world.State()).GameDay + 1;
            var atHome = await world.Advance(day, home, 2600);
            Assert.Equal(49_000, atHome.Money);
            Assert.DoesNotContain(atHome.PassOutLetters, item => item.Day == day);
        }
        await world.Edit((state, _) => state.Money = 9);
        var poor = await world.Advance(7, "Town", 2600);
        Assert.Equal(0, poor.PassOutLetters.Single(item => item.Day == 7).GoldLost);
    }

    [Fact]
    public async Task WithTheCommunityCenterRestoredMarlonHelpsForFreeAndJojaNever()
    {
        using var world = await Start("passout_marlon");
        async Task<List<PassOutLetter>> Nights(int count)
        {
            var letters = new List<PassOutLetter>();
            for (int i = 0; i < count; i++)
            {
                await world.Edit((state, progress) => { state.Money = 5_000; state.RentDebt = 0; progress.PassOutLetters.Clear(); });
                int day = (await world.State()).GameDay + 1;
                letters.Add(Assert.Single((await world.Advance(day, "Forest", 2600)).PassOutLetters));
            }
            return letters;
        }

        var before = await Nights(20);
        Assert.DoesNotContain(before, letter => letter.Mail == "passedOut4");
        Assert.All(before, letter => Assert.Equal(500, letter.GoldLost));

        await world.Edit((_, progress) => { foreach (string room in Rooms) progress.Milestones.Rooms.Add(room); });
        var after = await Nights(40);
        Assert.DoesNotContain(after, letter => letter.Mail == "passedOut1");
        Assert.Contains(after, letter => letter.Mail == "passedOut4");
        Assert.All(after, letter => Assert.Equal(letter.Mail == "passedOut4" ? 0 : 500, letter.GoldLost));
    }

    [Fact]
    public async Task LeavingOutWhereTheDayEndedDoesNotAvoidTheCharge()
    {
        using var world = await Start("passout_seen", ("Game:CheckBedLocation", "true"));
        await world.Edit((state, _) => state.Money = 5_000);
        await world.StandAt("Town");
        var caught = await world.Advance(2);
        Assert.Equal(4_500, caught.Money);
        Assert.Equal("Town", caught.PassOutCharge!.Location);
        await world.StandAt("FarmHouse");
        Assert.Equal(4_500, (await world.Advance(3)).Money);
        // Out in the valley, but claiming to have fainted at home.
        await world.StandAt("Beach");
        Assert.Equal(4_050, (await world.Advance(4, "FarmHouse", 2600)).Money);
    }

    // ── The day change ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheDayMovesOnOnceInOrderAndNoFasterThanAllowed()
    {
        using var world = await Start("day_order", ("Game:MinSecondsPerDay", "20"));
        await world.Edit((state, _) => state.Money = 1_000);
        Guid id = Guid.NewGuid();
        Assert.Equal(900, (await world.Advance(2, "Town", 2600, id)).Money);
        // The same request again: the same morning, no second charge.
        var replay = await world.Advance(2, "Town", 2600, id);
        Assert.Equal((2, 900L), (replay.GameDay, replay.Money));
        // Another one at once is too fast.
        Assert.Equal(HttpStatusCode.BadRequest, (await world.TryAdvance(3)).StatusCode);
        await world.Edit((_, progress) => progress.LastDayAdvancedUtc = DateTime.UtcNow.AddSeconds(-21));
        // A day already lived, or one skipped, is refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await world.TryAdvance(2)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await world.TryAdvance(4)).StatusCode);
        Assert.Equal(3, (await world.Advance(3)).GameDay);
    }

    [Fact]
    public async Task TheBedtimeIsHeldToTheClock()
    {
        using var world = await Start("bed_clock", ("Game:BoundMachineClock", "true"));
        // 70 real seconds into the day nobody went to bed at 25:30: 100 minutes and the half hour of slack.
        await world.Edit((_, progress) => progress.LastDayAdvancedUtc = DateTime.UtcNow.AddSeconds(-70));
        await world.Advance(2, bedTime: 2530);
        var progress = await world.Progress();
        Assert.Equal(1, progress.MachineClockDay);
        Assert.InRange(progress.MachineClockMinute, 360 + 130, 360 + 145);
        // Nor earlier than something already done that day.
        await world.Edit((_, edited) =>
        {
            edited.LastDayAdvancedUtc = DateTime.UtcNow.AddSeconds(-900);
            edited.MachineClockDay = 2;
            edited.MachineClockMinute = 1320;
        });
        await world.Advance(3, bedTime: 900);
        Assert.Equal(1320, (await world.Progress()).MachineClockMinute);
    }

    [Fact]
    public async Task ExhaustionIsKeptWithTheSession()
    {
        using var world = await Start("exhausted");
        (await world.Client.PostAsJsonAsync("/api/game/session",
            new PlayerSession(1, "Town", 3f, -4f, 0f, -1f, 1500, 40, 90, true))).EnsureSuccessStatusCode();
        var raw = await world.Client.GetFromJsonAsync<JsonElement>("/api/game/state");
        Assert.True(raw.GetProperty("session").GetProperty("exhausted").GetBoolean());
    }

    // ── Weather and luck ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task RainAfterAStormIsStillAStormButTheForecastSaysRain()
    {
        using var world = await Start("storm_tail");
        var calendar = DailyEventTests.LoadCalendar();
        int Base(int day) => FarmWeather.ForDay(day, world.UserId, calendar);
        // Any save has a storm followed by rain within some years.
        int storm = Enumerable.Range(5, 4000).First(day => Base(day) == FarmWeather.Storm && Base(day + 1) == FarmWeather.Rain);
        await world.Edit((state, _) => state.GameDay = storm);
        Assert.Equal(new FarmWeatherForecast(FarmWeather.Storm, FarmWeather.Rain), (await world.State()).Weather);
        await world.Edit((state, _) => state.GameDay = storm + 1);
        Assert.Equal(FarmWeather.Storm, (await world.State()).Weather!.Today);
        // A dry day in between ends it.
        int rain = Enumerable.Range(5, 4000).First(day => !FarmWeather.IsRain(Base(day)) && Base(day + 1) == FarmWeather.Rain) + 1;
        await world.Edit((state, _) => state.GameDay = rain);
        Assert.Equal(FarmWeather.Rain, (await world.State()).Weather!.Today);
    }

    [Fact]
    public async Task TheSeasonsSongsTakeTurnsOnDryDays()
    {
        using var world = await Start("songs");
        var calendar = DailyEventTests.LoadCalendar();
        int song = 0;
        for (int day = 29; day <= 48; day++)
        {
            if (day == 29) song = 1;
            else if (!FarmWeather.IsRain(FarmWeather.ForDay(day, world.UserId, calendar))) song = song % 3 + 1;
            await world.Edit((state, _) => state.GameDay = day);
            Assert.Equal(song, (await world.State()).SongIndex);
        }
    }

    [Fact]
    public void FixedWeatherDays()
    {
        var calendar = DailyEventTests.LoadCalendar();
        for (int save = 0; save < 20; save++)
        {
            var id = Guid.NewGuid();
            int On(int day) => FarmWeather.ForDay(day, id, calendar);
            Assert.Equal(FarmWeather.Rain, On(3));
            foreach (int day in new[] { 1, 2, 4, 29, 57, 85, 113 }) Assert.Equal(FarmWeather.Clear, On(day));
            // Summer 13 and 26, every year; winter 14 to 16 (the Night Market is open on 15 to 17).
            foreach (int year in new[] { 0, 1, 2 })
            {
                Assert.Equal(FarmWeather.Storm, On(year * 112 + 28 + 13));
                Assert.Equal(FarmWeather.Storm, On(year * 112 + 28 + 26));
                for (int date = 14; date <= 16; date++) Assert.Equal(FarmWeather.Clear, On(year * 112 + 84 + date));
                Assert.Equal(FarmWeather.Festival, On(year * 112 + 13));
            }
        }
    }

    [Fact]
    public void DailyLuckIsBetweenMinusAndPlusATenth()
    {
        var id = Guid.NewGuid();
        var lucks = Enumerable.Range(1, 2000).Select(day => DailyLuck.For(id, day)).ToArray();
        Assert.All(lucks, luck => Assert.InRange(luck, -0.1, 0.1));
        Assert.InRange(lucks.Average(), -0.01, 0.01);
        Assert.Contains(lucks, luck => luck < -0.07);
        Assert.Contains(lucks, luck => luck > 0.07);
        Assert.Equal(lucks, Enumerable.Range(1, 2000).Select(day => DailyLuck.For(id, day)));
    }
}
