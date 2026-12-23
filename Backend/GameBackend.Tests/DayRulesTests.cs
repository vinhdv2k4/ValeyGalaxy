using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

/// <summary>The day's clock, the ten minutes before sleeping, the gold ledger, the night's order and the save's version.</summary>
[Collection("Database")]
public sealed class DayRulesTests
{
    private static readonly Guid Run = Guid.NewGuid();
    private static readonly DateTime Noon = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private static PlayerSession Saved(long? dayMs, int day = 3, Guid? run = null, int time = 600) =>
        new(day, "Farm", 5f, -5f, 0f, -1f, time, 100, 100) { DayMs = dayMs, Run = run ?? Run, SavedUtc = Noon };

    // ── The clock alone ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheClockFollowsRealTimeWhileTheGameRuns()
    {
        long At(long claimed, int seconds) => DayClock.Resolve(Saved(100_000), 3, claimed, Run, Noon.AddSeconds(seconds), null);
        Assert.Equal(130_000, At(130_000, 30));
        // Not faster than real time, however often it is asked.
        Assert.Equal(130_000, At(800_000, 30));
        Assert.Equal(100_000, At(800_000, 0));
        // Nor held back (a menu, a dialogue), beyond a few seconds of loading.
        Assert.Equal(125_000, At(100_000, 30));
        Assert.Equal(127_000, At(127_000, 30));
        // After a long silence the client may have stood still, but never goes back.
        Assert.Equal(100_000, At(90_000, 300));
        Assert.Equal(400_000, At(900_000, 300));
        // The day ends at 2:00.
        Assert.Equal(DayClock.LengthMs, DayClock.Resolve(Saved(DayClock.LengthMs - 1000), 3, long.MaxValue, Run, Noon.AddSeconds(30), null));
    }

    [Fact]
    public void ClosingTheGameStopsTheClockWhereItWas()
    {
        // Hours later, a new start of the game: the saved time, whatever is claimed.
        foreach (long claimed in new long[] { 0, 250_000, 900_000 })
            Assert.Equal(250_000, DayClock.Resolve(Saved(250_000), 3, claimed, Guid.NewGuid(), Noon.AddHours(5), null));
    }

    [Fact]
    public void ANewDayStartsFromNothing()
    {
        // The night's screens are up: the clock waits at 0, then runs.
        Assert.Equal(0, DayClock.Resolve(Saved(0), 3, 0, Run, Noon.AddSeconds(30), null));
        Assert.Equal(7_000, DayClock.Resolve(Saved(0), 3, 7_000, Run, Noon.AddSeconds(30), null));
        // Yesterday's session counts for nothing; the day is no older than the night before it.
        Assert.Equal(20_000, DayClock.Resolve(Saved(880_000, day: 2), 3, 900_000, Run, Noon, Noon.AddSeconds(-20)));
        Assert.Equal(60_000, DayClock.Resolve(null, 1, 900_000, Run, Noon, null));
    }

    [Fact]
    public void AnOldSessionTakesItsClockFromTheTime()
    {
        Assert.Equal(0, Saved(null).ClockMs);
        Assert.Equal(DayClock.LengthMs, Saved(null, time: 2600).ClockMs);
        for (int minutes = 360; minutes <= 1560; minutes += 10)
        {
            int time = minutes / 60 * 100 + minutes % 60;
            Assert.Equal(time, DayClock.TimeAt(DayClock.MsAt(time)));
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(599_000, false)] // 9:59
    [InlineData(600_000, true)]  // 10:00
    [InlineData(900_000, true)]
    public void SleepingTakesTenMinutes(long dayMs, bool allowed)
    {
        string? refusal = DayClock.SleepRefusal(dayMs);
        Assert.Equal(allowed, refusal == null);
        if (dayMs == 599_000) Assert.Contains("0:01", refusal);
        if (dayMs == 0) Assert.Contains("10:00", refusal);
    }

    [Fact]
    public void TheBalanceFileIsChecked()
    {
        Assert.Equal((900, 600), (Balance.Day.SecondsPerDay, Balance.Day.SecondsToSleep));
        Assert.Throws<InvalidDataException>(() => Balance.Parse("{}"));
        Assert.Throws<InvalidDataException>(() => Balance.Parse("""
            {"day":{"secondsPerDay":300,"secondsToSleep":600},"passOut":{"goldPercent":10,"goldLimit":1},"rent":{"starterLotGold":1,"days":7},"market":{"outOfSeasonPercent":115,"animalWinterPercent":110,"freeGold":0,"goldPerPercent":1,"largestDropPercent":40,"recoveryPercentPerDay":20,"minPercent":60,"maxPercent":125},"ledgerDays":5}
            """));
    }

    [Fact]
    public void SaveStepsRunOnceInOrder()
    {
        var ran = new List<int>();
        Action<PlayerProgress>[] steps = [_ => ran.Add(1), _ => ran.Add(2), _ => ran.Add(3)];
        var progress = new PlayerProgress { SaveVersion = 1 };
        SaveMigrations.Apply(progress, steps);
        SaveMigrations.Apply(progress, steps);
        Assert.Equal([2, 3], ran);
        Assert.Equal(3, progress.SaveVersion);
        // A save from a newer server is not touched.
        Assert.Throws<InvalidOperationException>(() => SaveMigrations.Apply(new PlayerProgress { SaveVersion = 4 }, steps));
    }

    // ── Through the server ───────────────────────────────────────────────────────────────────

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

        public async Task<T> Db<T>(Func<GameDb, Task<T>> use)
        {
            using var scope = Factory.Services.CreateScope();
            return await use(scope.ServiceProvider.GetRequiredService<GameDb>());
        }

        public Task Edit(Action<PlayerState, PlayerProgress> change) => Db(async db =>
        {
            var state = await db.PlayerStates.SingleAsync(item => item.UserId == UserId);
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            change(state, progress);
            state.ProgressJson = JsonSerializer.Serialize(progress);
            return await db.SaveChangesAsync();
        });

        /// <summary>As if the last session had been saved this long ago.</summary>
        public Task Age(TimeSpan by) => Edit((state, _) =>
        {
            var session = PlayerSession.Parse(state.SessionJson)!;
            state.SessionJson = JsonSerializer.Serialize(session with { SavedUtc = session.SavedUtc - by });
        });

        public Task<List<MoneyEntry>> Ledger() =>
            Db(db => db.MoneyEntries.AsNoTracking().Where(e => e.UserId == UserId).OrderBy(e => e.Id).ToListAsync());

        public async Task<GameSnapshot> State() => (await Client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;

        public async Task<SessionSaved> Save(int day, long dayMs, Guid run, int rest = 0)
        {
            using var response = await Client.PostAsJsonAsync("/api/game/session",
                new PlayerSession(day, "FarmHouse", 5f, -5f, 0f, -1f, 600, 100, 100) { DayMs = dayMs, Run = run, RestEnergy = rest });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<SessionSaved>())!;
        }

        public Task<HttpResponseMessage> Sleep(int day, long dayMs, Guid run, bool skip = false, Guid? id = null) =>
            Client.PostAsJsonAsync("/api/game/day/advance",
                new AdvanceDayRequest(id ?? Guid.NewGuid(), day, DayMs: dayMs, Run: run, SkipDayLock: skip));
    }

    private static async Task<World> Start(string name, params (string Key, string Value)[] settings)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-day-rules-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "rules.db"), "DayRulesTestsSecret_2026_LongEnoughToSign",
            builder => { foreach (var (key, value) in settings) builder.UseSetting(key, value); });
        var client = factory.CreateClient();
        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
        registration.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();
        Guid userId = (await scope.ServiceProvider.GetRequiredService<GameDb>().Users.SingleAsync(u => u.Username == name)).Id;
        return new World { Directory = directory, Factory = factory, Client = client, UserId = userId };
    }

    private static readonly (string, string) Enforced = ("Game:EnforceDayClock", "true");

    [Fact]
    public async Task TheDayCannotBeSleptThroughBeforeTenMinutes()
    {
        using var world = await Start("ten_minutes", Enforced);
        var run = Guid.NewGuid();
        Assert.Equal(0, (await world.Save(1, 0, run)).DayMs);
        // A made-up time: the server only counts what really passed.
        using (var early = await world.Sleep(2, 900_000, run))
        {
            Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
            Assert.Contains("ngủ qua ngày", (await early.Content.ReadFromJsonAsync<ApiError>())!.Error);
        }
        // Nor does asking for it many times add up.
        for (int i = 0; i < 20; i++) await world.Save(1, 900_000, run);
        Assert.InRange((await world.State()).Session!.ClockMs, 0, 30_000);
        Assert.Equal(1, (await world.State()).GameDay);

        await world.Age(TimeSpan.FromSeconds(590));
        Assert.Equal(HttpStatusCode.BadRequest, (await world.Sleep(2, 560_000, run)).StatusCode);
        await world.Age(TimeSpan.FromSeconds(10));
        using (var night = await world.Sleep(2, 600_000, run)) night.EnsureSuccessStatusCode();
        // The counter starts over with the new day.
        Assert.Equal(2, (await world.State()).GameDay);
        Assert.Equal(HttpStatusCode.BadRequest, (await world.Sleep(3, 600_000, run)).StatusCode);
    }

    [Fact]
    public async Task QuittingKeepsTheMinutesAlreadyPlayed()
    {
        using var world = await Start("quit_counter", Enforced);
        var run = Guid.NewGuid();
        await world.Save(1, 0, run);
        await world.Age(TimeSpan.FromSeconds(300));
        var saved = await world.Save(1, 300_000, run, rest: 40);
        Assert.InRange(saved.DayMs, 299_000, 300_000);

        // Three hours away from the game add nothing; the day goes on from its fifth minute.
        await world.Age(TimeSpan.FromHours(3));
        var session = (await world.State()).Session!;
        Assert.Equal(saved.DayMs, session.DayMs);
        Assert.Equal(DayClock.TimeAt(saved.DayMs), session.Time);
        Assert.Equal(40, session.RestEnergy);
        var again = Guid.NewGuid();
        var resumed = await world.Save(1, 900_000, again);
        Assert.Equal(saved.DayMs, resumed.DayMs);
        // What resting gave today is not forgotten either.
        Assert.Equal(40, resumed.RestEnergy);
        Assert.Equal(HttpStatusCode.BadRequest, (await world.Sleep(2, 900_000, again)).StatusCode);
        await world.Age(TimeSpan.FromSeconds(301));
        (await world.Sleep(2, 900_000, again)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task OnlyAdminsSkipTheTenMinutes()
    {
        using var world = await Start("not_an_admin", Enforced);
        await world.Save(1, 0, Run);
        Assert.Equal(HttpStatusCode.BadRequest, (await world.Sleep(2, 0, Run, skip: true)).StatusCode);
    }

    [Fact]
    public async Task AnAdminSkipsThemOnlyWhenAsked()
    {
        using var world = await Start("future_admin", Enforced, ("Admin:Usernames", "day-tester"));
        await world.Db(db => db.Users.Where(u => u.Id == world.UserId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.UsernameKey, "DAY-TESTER")));
        await world.Save(1, 0, Run);
        Assert.Equal(HttpStatusCode.BadRequest, (await world.Sleep(2, 0, Run)).StatusCode);
        (await world.Sleep(2, 0, Run, skip: true)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task TheClockRunsOutAtTwoWhateverTheNightBefore()
    {
        using var world = await Start("two_o_clock", Enforced);
        await world.Save(1, 0, Run);
        await world.Age(TimeSpan.FromSeconds(1_000));
        var saved = await world.Save(1, 950_000, Run);
        Assert.Equal(DayClock.LengthMs, saved.DayMs);
        Assert.Equal(2600, (await world.State()).Session!.Time);
        (await world.Sleep(2, 950_000, Run)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task EveryChangeOfGoldIsInTheLedgerOnce()
    {
        using var world = await Start("ledger");
        await world.Edit((state, _) =>
        {
            state.Money = 1_000;
            state.GameDay = 7;
            state.ShippingJson = JsonSerializer.Serialize(new[] { new ShippingEntry("parsnip", 10, 35) });
        });
        var id = Guid.NewGuid();
        (await world.Sleep(8, 0, Run, id: id)).EnsureSuccessStatusCode();
        // The same request again changes nothing.
        (await world.Sleep(8, 0, Run, id: id)).EnsureSuccessStatusCode();
        Assert.Equal(1_050, (await world.State()).Money);
        var entries = await world.Ledger();
        // The sales first, then the week's rent, both of the day that ended.
        Assert.Equal([(MoneyReason.Shipping, 350L, 1_350L, 7), (MoneyReason.Rent, -300L, 1_050L, 7)],
            entries.Select(e => (e.Reason, e.Amount, e.Balance, e.GameDay)));
    }

    [Fact]
    public async Task GoldNeverGoesBelowNothing()
    {
        using var world = await Start("broke");
        await world.Edit((state, _) => { state.Money = 120; state.GameDay = 7; });
        (await world.Sleep(8, 0, Run)).EnsureSuccessStatusCode();
        var state = await world.State();
        Assert.Equal((0L, 180L), (state.Money, state.RentDebt));
        Assert.Equal(-120, Assert.Single(await world.Ledger()).Amount);
        await world.Db(async db =>
        {
            Assert.False(await MoneyLedger.Change(db, world.UserId, -1, MoneyReason.AuctionBid));
            Assert.True(await MoneyLedger.Change(db, world.UserId, 50, MoneyReason.AuctionRefund));
            return await db.SaveChangesAsync();
        });
        Assert.Equal(50, (await world.State()).Money);
        Assert.Equal((50L, 50L), (await world.Ledger()).Select(e => (e.Amount, e.Balance)).Last());
    }

    [Fact]
    public async Task AnOldSaveIsBroughtUpToDateWithoutLosingAnything()
    {
        using var world = await Start("old_save");
        await world.Edit((state, progress) =>
        {
            state.Money = 4_321;
            state.GameDay = 5;
            progress.SaveVersion = 0;
            progress.StardropsEaten = 2;
            // A session of the old game: a time of day and no clock.
            state.SessionJson = """{"Day":5,"Location":"Farm","X":64,"Y":-15,"FacingX":0,"FacingY":-1,"Time":1200,"Stamina":80,"Health":100}""";
        });
        var state = await world.State();
        Assert.Equal((4_321L, 5, 2), (state.Money, state.GameDay, state.StardropsEaten));
        Assert.Equal(DayClock.MsAt(1200), state.Session!.DayMs);
        Assert.Equal((900, 600), (state.Rules!.SecondsPerDay, state.Rules.SecondsToSleep));
        (await world.Sleep(6, 0, Run)).EnsureSuccessStatusCode();
        string json = await world.Db(db => db.PlayerStates.Where(s => s.UserId == world.UserId).Select(s => s.ProgressJson).SingleAsync());
        Assert.Equal(SaveMigrations.Current, PlayerProgress.FromJson(json).SaveVersion);
    }
}
