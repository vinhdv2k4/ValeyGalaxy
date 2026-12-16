using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Parity of the mine monsters' kills with GameLocation.damageMonster / monsterDrop, MineShaft.monsterDrop,
/// Monster.parseMonsterInfo and the monsters' getExtraDropItems (1.5).
/// </summary>
[Collection("Database")]
public sealed class MonsterParityTests
{
    [Fact]
    public void ExperienceAndNamesFollowTheConstructors()
    {
        // Data/Monsters experience; BigSlime(position, mineArea) x2 at 40, x3 at 80 and in the cavern.
        Assert.Equal(3, MonsterRules.Resolve("GreenSlime", 5)!.Experience);
        Assert.Equal("Frost Jelly", MonsterRules.Resolve("GreenSlime", 50)!.Name);
        Assert.Equal(6, MonsterRules.Resolve("GreenSlime", 50)!.Experience);
        Assert.Equal(10, MonsterRules.Resolve("GreenSlime", 90)!.Experience);
        Assert.Equal(7, MonsterRules.Resolve("BigSlime", 20)!.Experience);
        Assert.Equal(14, MonsterRules.Resolve("BigSlime", 50)!.Experience);
        Assert.Equal(21, MonsterRules.Resolve("BigSlime", 85)!.Experience);
        Assert.Equal(21, MonsterRules.Resolve("BigSlime", 150)!.Experience);
        Assert.Equal(5, MonsterRules.Resolve("RockGolem", 35)!.Experience);
        Assert.Equal(15, MonsterRules.Resolve("Bat", 90)!.Experience);
        Assert.Equal(22, MonsterRules.Resolve("Bat", 180)!.Experience);
        // The quarry's bats are Haunted Skulls: Lava Bat stats, no drops of their own.
        var skull = MonsterRules.Resolve("Bat", 77377)!;
        Assert.Equal("Haunted Skull", skull.Name);
        Assert.Equal(15, skull.Experience);
        for (int seed = 0; seed < 200; seed++)
            Assert.Empty(MonsterRules.RollDrops(skull, "Bat", 77377, false, -1, false, false, 5, 5, 3, new Random(seed)));
        Assert.Null(MonsterRules.Resolve("Dragon", 20));
    }

    [Fact]
    public void KindsLiveOnTheirFloors()
    {
        Assert.True(MonsterRules.LivesOn("RockCrab", 12));
        Assert.False(MonsterRules.LivesOn("RockCrab", 50));
        Assert.True(MonsterRules.LivesOn("RockGolem", 33));
        Assert.False(MonsterRules.LivesOn("Skeleton", 20));
        Assert.True(MonsterRules.LivesOn("Skeleton", 75));
        Assert.False(MonsterRules.LivesOn("SquidKid", 85));
        Assert.True(MonsterRules.LivesOn("SquidKid", 95));
        Assert.False(MonsterRules.LivesOn("Mummy", 60));
        Assert.True(MonsterRules.LivesOn("Mummy", 130));
        Assert.False(MonsterRules.LivesOn("IridiumCrab", 130));
        Assert.True(MonsterRules.LivesOn("IridiumCrab", 150));
        Assert.True(MonsterRules.LivesOn("Bat", 77377));
    }

    [Fact]
    public void DropsFollowMonsterDrop()
    {
        // A negative index is a resource debris of 1-3: Sludge's -4 is Coal, the Ghost's -6 Gold Ore.
        Assert.Equal(382, MonsterRules.DebrisResource(4));
        Assert.Equal(384, MonsterRules.DebrisResource(6));
        var sludge = MonsterRules.Resolve("RedSlime", 90)!;
        bool coal = false;
        for (int seed = 0; seed < 400 && !coal; seed++)
            coal = MonsterRules.RollDrops(sludge, "RedSlime", 90, false, -1, false, false, 1, 1, 1, new Random(seed))
                .Any(find => find.ItemId == "object_382" && find.Amount is >= 1 and <= 3);
        Assert.True(coal);

        // The special item replaces every other drop; its rings are objects.
        var crab = MonsterRules.Resolve("RockCrab", 12)!;
        for (int x = 0; x < 30; x++)
        {
            var special = MonsterRules.RollDrops(crab, "RockCrab", 12, true, -1, false, true, x, 7, 4, new Random(x));
            Assert.Single(special);
            Assert.DoesNotContain("ring_", special[0].ItemId);
        }

        // The Burglar's Ring rolls the data drops again: a Bat's wing (90%, 40%) comes about twice as often.
        var bat = MonsterRules.Resolve("Bat", 20)!;
        int Wings(bool burglar)
        {
            int total = 0;
            for (int seed = 0; seed < 2000; seed++)
                total += MonsterRules.RollDrops(bat, "Bat", 20, false, -1, false, burglar, 1, 1, 1, new Random(seed))
                    .Count(find => find.ItemId == "object_767");
            return total;
        }
        int plain = Wings(false), doubled = Wings(true);
        Assert.InRange(plain, 2400, 2800);
        Assert.InRange(doubled, 4900, 5500);

        // A Skeleton's Bone Sword (4%), an Armored Bug's Bug Steak (10%) only in the cavern.
        var skeleton = MonsterRules.Resolve("Skeleton", 75)!;
        int swords = Enumerable.Range(0, 3000).Count(seed => MonsterRules.RollDrops(skeleton, "Skeleton", 75, false, -1,
            false, false, 1, 1, 1, new Random(seed)).Any(find => find.ItemId == "weapon_5"));
        Assert.InRange(swords, 80, 170);
        Assert.DoesNotContain(Enumerable.Range(0, 500).SelectMany(seed => MonsterRules.ExtraDrops("Bug", 20, -1, new Random(seed))),
            find => find.ItemId == "object_874");
        Assert.Contains(Enumerable.Range(0, 500).SelectMany(seed => MonsterRules.ExtraDrops("Bug", 130, -1, new Random(seed))),
            find => find.ItemId == "object_874");
    }

    [Fact]
    public void SlimeColoursGiveTheirExtraDrops()
    {
        static int Rgb(int r, int g, int b) => r << 16 | g << 8 | b;
        // Floors 40-79: the 1% red channel of 180 makes a grey-white slime: two Stone.
        Assert.True(MonsterRules.SlimeColorPlausible(50, Rgb(180, 255 - 210 / 3, 210)));
        Assert.Contains(MonsterRules.ExtraDrops("GreenSlime", 50, Rgb(180, 185, 210), new Random(1)),
            find => find.ItemId == "object_390" && find.Amount == 2);
        // The special item's black jelly: Coal.
        Assert.Contains(MonsterRules.ExtraDrops("GreenSlime", 50, 0, new Random(1)), find => find.ItemId == "object_382");
        // Floors 80+: green 255 (1%) and a blue of red / k under 50: two Gold Ore.
        Assert.True(MonsterRules.SlimeColorPlausible(90, Rgb(240, 255, 240 / 6)));
        Assert.Contains(MonsterRules.ExtraDrops("RedSlime", 90, Rgb(240, 255, 40), new Random(1)),
            find => find.ItemId == "object_384" && find.Amount == 2);
        // A colour the floor cannot give is ignored: a black slime on floor 10 gives no Coal.
        Assert.False(MonsterRules.SlimeColorPlausible(10, 0));
        Assert.Empty(MonsterRules.ExtraDrops("GreenSlime", 10, 0, new Random(1)));
        // An ordinary green slime gives nothing extra.
        Assert.True(MonsterRules.SlimeColorPlausible(10, Rgb(220 / 4, 220, 35)));
        Assert.Empty(MonsterRules.ExtraDrops("GreenSlime", 10, Rgb(55, 220, 35), new Random(1)));
    }

    [Fact]
    public async Task KillsAreCheckedAndGiveCombatExperienceDropsAndCounts()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-monsters-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "monsters.db"),
            "MonsterParityTestsSecret_2026_LongEnoughToSign");
        try
        {
            using var client = factory.CreateClient();
            using var registration = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("monsterkill", "monsterkill@example.com", "Password123!", "Password123!"));
            registration.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                var user = await db.Users.SingleAsync(u => u.Username == "monsterkill");
                var state = await db.PlayerStates.SingleAsync(s => s.UserId == user.Id);
                state.GameDay = 6;
                state.BagSize = 36;
                await db.SaveChangesAsync();
            }
            async Task StandAt(string location, int x, int y) =>
                (await client.PostAsJsonAsync("/api/world/presence/sync",
                    new { location, x = x + 0.5f, y = 0.5f - y, facingX = 0, facingY = -1 })).EnsureSuccessStatusCode();
            Task<HttpResponseMessage> Kill(string kind, int floor, int x, int y, int visit = 7, bool special = false) =>
                client.PostAsJsonAsync("/api/game/mine/kill",
                    new MonsterKillRequest(Guid.NewGuid(), floor, kind, visit, x, y, special));

            await StandAt("12", 10, 10);
            var before = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
            using (var response = await Kill("RockCrab", 12, 11, 10))
            {
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
                var snapshot = (await response.Content.ReadFromJsonAsync<GameSnapshot>())!;
                // gainExperience(4, 4): a Rock Crab's experience goes to Combat.
                Assert.Equal(before.SkillExperience[4] + 4, snapshot.SkillExperience[4]);
                Assert.Contains(snapshot.MonstersKilled, count => count.Name == "Rock Crab" && count.Count == 1);
                foreach (var find in snapshot.MineFinds ?? [])
                    Assert.Contains(snapshot.Inventory, stack => stack.ItemId == find.ItemId);
            }
            // A monster that does not live on the floor, a kill out of reach, or with no floor visit.
            Assert.Equal(HttpStatusCode.BadRequest, (await Kill("Mummy", 12, 11, 10)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Kill("RockCrab", 12, 40, 40)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Kill("RockCrab", 12, 11, 10, visit: 0)).StatusCode);
            // The floor's special item: once a visit; the next claim gets the ordinary drops.
            using (var first = await Kill("GreenSlime", 12, 10, 11, special: true))
            {
                var snapshot = (await first.Content.ReadFromJsonAsync<GameSnapshot>())!;
                Assert.Single(snapshot.MineFinds!);
                Assert.Equal(GameStateEndpoints.SpecialMineItem(12, 10, 11, 6).Replace("ring_", "object_"),
                    snapshot.MineFinds![0].ItemId);
            }
            using (var second = await Kill("GreenSlime", 12, 10, 12, special: true))
            {
                var snapshot = (await second.Content.ReadFromJsonAsync<GameSnapshot>())!;
                Assert.DoesNotContain(snapshot.MineFinds ?? [], find => find.ItemId.StartsWith("weapon_") ||
                    find.ItemId.StartsWith("boot_"));
                Assert.Contains(snapshot.MonstersKilled, count => count.Name == "Green Slime" && count.Count == 2);
            }
        }
        finally
        {
            factory.Dispose();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    private static async Task<(HttpClient Client, IDisposable Factory, string Directory)> SignedIn(string name)
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-monsters-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var factory = DatabaseTestServer.Create(Path.Combine(directory, "monsters.db"),
            "MonsterParityTestsSecret_2026_LongEnoughToSign");
        var client = factory.CreateClient();
        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
        registration.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await registration.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var user = await db.Users.SingleAsync(u => u.Username == name);
            var state = await db.PlayerStates.SingleAsync(s => s.UserId == user.Id);
            state.GameDay = 6;
            state.BagSize = 36;
            await db.SaveChangesAsync();
        }
        return (client, factory, directory);
    }

    private static async Task StandAt(HttpClient client, string location, int x, int y) =>
        (await client.PostAsJsonAsync("/api/world/presence/sync",
            new { location, x = x + 0.5f, y = 0.5f - y, facingX = 0, facingY = -1 })).EnsureSuccessStatusCode();

    [Fact]
    public async Task TrampledStonesGiveNothingButAreStillChecked()
    {
        var (client, factory, directory) = await SignedIn("trample");
        try
        {
            Task<HttpResponseMessage> Stone(int floor, int visit, int x, int y, bool trampled, int index = 765) =>
                client.PostAsJsonAsync("/api/game/mine/stone",
                    new MineStoneRequest(Guid.NewGuid(), floor, visit, x, y, index, true, trampled));
            async Task<int> Mining() => (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.SkillExperience[3];

            await StandAt(client, "30", 10, 10);
            int before = await Mining();
            // A Dust Spirit's stomp (destroyObject with no farmer): no Mining experience, even for an iridium node.
            using (var trampled = await Stone(30, 3, 14, 10, trampled: true))
                Assert.True(trampled.IsSuccessStatusCode, await trampled.Content.ReadAsStringAsync());
            Assert.Equal(before, await Mining());
            // The tile is broken for the visit: the farmer cannot claim it afterwards.
            Assert.False((await Stone(30, 3, 14, 10, trampled: false)).IsSuccessStatusCode);
            Assert.Equal(before, await Mining());
            // Still validated: no floor visit, a bad floor, too far from the farmer.
            Assert.False((await Stone(30, 0, 15, 10, trampled: true)).IsSuccessStatusCode);
            Assert.False((await Stone(500, 3, 15, 10, trampled: true)).IsSuccessStatusCode);
            Assert.False((await Stone(30, 3, 60, 60, trampled: true)).IsSuccessStatusCode);
            Assert.False((await Stone(31, 3, 15, 10, trampled: true)).IsSuccessStatusCode);
            // A stone broken by the farmer still gives its experience.
            using (var mined = await Stone(30, 3, 11, 10, trampled: false))
                Assert.True(mined.IsSuccessStatusCode, await mined.Content.ReadAsStringAsync());
            Assert.Equal(before + GameStateEndpoints.MineStoneExperience(765, true), await Mining());
        }
        finally
        {
            client.Dispose();
            factory.Dispose();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task HeldPinkCakeIsCheckedAndGivenOnceAVisit()
    {
        var (client, factory, directory) = await SignedIn("pinkcake");
        try
        {
            Task<HttpResponseMessage> Kill(string kind, int floor, int x, int y, bool held) =>
                client.PostAsJsonAsync("/api/game/mine/kill",
                    new MonsterKillRequest(Guid.NewGuid(), floor, kind, 4, x, y, false, -1, held));
            async Task<int> Cakes() => (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!
                .Inventory.Where(stack => stack.ItemId == "object_221").Sum(stack => stack.Amount);

            // Floors 1-39: no BigSlime carries one.
            await StandAt(client, "12", 10, 10);
            using (var early = await Kill("BigSlime", 12, 11, 10, held: true))
                Assert.True(early.IsSuccessStatusCode, await early.Content.ReadAsStringAsync());
            Assert.Equal(0, await Cakes());
            await StandAt(client, "50", 10, 10);
            // Only a BigSlime holds one.
            using (var slime = await Kill("GreenSlime", 50, 11, 10, held: true)) Assert.True(slime.IsSuccessStatusCode);
            Assert.Equal(0, await Cakes());
            using (var first = await Kill("BigSlime", 50, 11, 10, held: true))
                Assert.True(first.IsSuccessStatusCode, await first.Content.ReadAsStringAsync());
            Assert.Equal(1, await Cakes());
            // One a floor visit.
            using (var second = await Kill("BigSlime", 50, 10, 11, held: true)) Assert.True(second.IsSuccessStatusCode);
            Assert.Equal(1, await Cakes());
            // Without the flag the server never rolls one itself.
            Assert.DoesNotContain(Enumerable.Range(0, 2000).SelectMany(seed => MonsterRules.ExtraDrops("BigSlime", 90, -1, new Random(seed))),
                find => find.ItemId == "object_221");
        }
        finally
        {
            client.Dispose();
            factory.Dispose();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
