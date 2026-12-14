using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Help Wanted quests: what the billboard posts, and taking one from posting to reward.</summary>
[Collection("Database")]
public sealed class QuestTests
{
    private static QuestContext Context(int seed, int day, int deepestMine = 0) =>
        new(seed, day, (day - 1) / 112 + 1, new DailyEvents.FarmDate(day).Season, new DailyEvents.FarmDate(day).DayOfSeason,
            ["Abigail", "Clint", "Demetrius", "Emily", "Gus", "Haley", "Harvey", "Lewis", "Marnie", "Maru", "Robin",
             "Sam", "Sebastian", "Willy", "Wizard"],
            deepestMine, 3, 2, 2, WizardMet: false, CcVault: false, KnowsFurnace: true,
            ItemIdOf: index => ObjectItemIds.ForIndex(index));

    [Fact]
    public void PostingsAreStableAndUseOnlyKnownText()
    {
        var strings = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(
            SourceDirectory(), "..", "..", "Assets", "Resources", "Quests", "QuestStrings.json")))!;
        var kinds = new HashSet<string>();
        for (int day = 2; day <= 224; day++)
        {
            var quest = DailyQuestGenerator.QuestOfTheDay(Context(12345, day, deepestMine: day * 2));
            var again = DailyQuestGenerator.QuestOfTheDay(Context(12345, day, deepestMine: day * 2));
            Assert.Equal(JsonSerializer.Serialize(quest), JsonSerializer.Serialize(again));
            if (quest == null) continue;
            kinds.Add(quest.Kind);
            Assert.False(string.IsNullOrEmpty(quest.Target));
            Assert.True(quest.Number > 0);
            Assert.NotEqual("Wizard", quest.Target); // the Wizard is not met yet
            foreach (var text in quest.Description.Concat(quest.TargetMessage))
            {
                if (text.Key.Length > 0) Assert.True(strings.ContainsKey(text.Key), text.Key);
                foreach (string arg in text.Args.Where(arg => arg.StartsWith("text:", StringComparison.Ordinal)))
                    Assert.True(strings.ContainsKey(arg[5..].Split('|')[0]), arg);
            }
        }
        Assert.Equal(new[] { QuestKinds.Delivery, QuestKinds.Fishing, QuestKinds.Monster, QuestKinds.Resource },
            kinds.OrderBy(kind => kind).ToArray());
        Assert.Null(DailyQuestGenerator.QuestOfTheDay(Context(12345, 1)));
    }

    [Fact]
    public void SlayQuestsNameMonstersByTheFloorTheyLiveOn()
    {
        Assert.Equal("Bat", MineMonsterNames.For("Bat", 20));
        Assert.Equal("Lava Bat", MineMonsterNames.For("Bat", 150));   // Skull Cavern floor 30
        Assert.Equal("Iridium Bat", MineMonsterNames.For("Bat", 171));
        Assert.Equal("Sludge", MineMonsterNames.For("GreenSlime", 130)); // the cavern's purple slimes
        Assert.Equal("Serpent", MineMonsterNames.For("Serpent", 140));
        Assert.Equal("Carbon Ghost", MineMonsterNames.For("CarbonGhost", 160));
        Assert.Null(MineMonsterNames.For("Dragon", 140));
    }

    [Fact]
    public void CookingRecipesComeFromTheStartSkillsAndFriends()
    {
        var known = CookingRecipeBook.Known(skill => skill == 2 ? 2 : 0, npc => npc == "Emily" ? 750 : 0)
            .Select(recipe => recipe.Name).ToArray();
        Assert.Contains("Fried Egg", known);    // default
        Assert.Contains("Salad", known);        // f Emily 3
        Assert.DoesNotContain("Omelet", known); // the Queen of Sauce
        Assert.DoesNotContain("Cheese Cauli.", known); // f Pam 3
    }

    [Fact]
    public void ProgressCountsAndUnfinishedDailyQuestsExpire()
    {
        var progress = new PlayerProgress();
        progress.QuestBoard = new QuestBoardState
        {
            Day = 10,
            Offer = new DailyQuest { Id = Guid.NewGuid(), Kind = QuestKinds.Monster, Monster = "Green Slime", Number = 2, Reward = 120, Target = "Lewis" }
        };
        Assert.Null(QuestJournal.Accept(progress, 10));
        Assert.NotNull(QuestJournal.Accept(progress, 10)); // one posting a day
        QuestJournal.OnMonsterKilled(progress, "Rock Crab");
        QuestJournal.OnMonsterKilled(progress, "Green Slime");
        Assert.Null(QuestJournal.TurnInFor(progress, "Lewis", null));
        QuestJournal.OnMonsterKilled(progress, "Green Slime");
        QuestJournal.OnMonsterKilled(progress, "Green Slime");
        var quest = Assert.Single(progress.Quests);
        Assert.Equal(2, quest.Progress);
        Assert.Same(quest, QuestJournal.TurnInFor(progress, "Lewis", null));

        var fishing = new DailyQuest { Id = Guid.NewGuid(), Kind = QuestKinds.Fishing, ItemId = "fish_129", Number = 3, DaysLeft = 2 };
        progress.Quests.Add(fishing);
        QuestJournal.OnFishCaught(progress, "fish_129", 2);
        QuestJournal.EndDay(progress);
        Assert.Equal(1, fishing.DaysLeft);
        QuestJournal.EndDay(progress);
        Assert.DoesNotContain(fishing, progress.Quests); // Farmer.dayupdate: the last day passed
    }

    [Fact]
    public async Task ADeliveryIsTakenFromTheBoardTurnedInAndPaidFromTheJournal()
    {
        string directory = Path.Combine(Path.GetTempPath(), "doan-quest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = DatabaseTestServer.Create(Path.Combine(directory, "quest.db"),
                "QuestTestsSecret_2026_LongEnough!");
            using var client = factory.CreateClient();
            using var register = await client.PostAsJsonAsync("/api/auth/register",
                new RegisterRequest("helpwanted", "quest@example.com", "Password123!", "Password123!"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            (await client.GetAsync("/api/game/state")).EnsureSuccessStatusCode();

            // ItemDeliveryQuest only writes to villagers the farmer has met.
            Assert.False((await client.PostAsJsonAsync("/api/game/npc/talk", new NpcTalkRequest(Guid.NewGuid(), "Nobody"))).IsSuccessStatusCode);
            string[] met = { "Robin", "Pierre", "Lewis", "Gus", "Emily", "Haley", "Abigail", "Clint" };
            foreach (string villager in met)
                (await client.PostAsJsonAsync("/api/game/npc/talk", new NpcTalkRequest(Guid.NewGuid(), villager))).EnsureSuccessStatusCode();
            // The first spring day with a delivery posted for this account.
            DailyQuest? posted = null;
            for (int day = 2; posted?.Kind != QuestKinds.Delivery; day++)
            {
                Assert.True(day < 28, "No delivery was posted in spring.");
                using (var scope = factory.Services.CreateScope())
                    await scope.ServiceProvider.GetRequiredService<GameDb>().PlayerStates
                        .ExecuteUpdateAsync(s => s.SetProperty(p => p.GameDay, day));
                posted = (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!.Quests!.Offer;
            }
            Assert.Contains(posted!.Target, met);

            Task<HttpResponseMessage> Post(string path, object body) => client.PostAsJsonAsync(path, body);
            Assert.False((await Post("/api/game/quests/accept", new QuestRequest(Guid.NewGuid()))).IsSuccessStatusCode);
            await Post("/api/world/presence/sync", new WorldPlayerSyncRequest(42.5f, -57.5f, 0, 1, "Town"));
            using (var accepted = await Post("/api/game/quests/accept", new QuestRequest(Guid.NewGuid())))
            {
                Assert.True(accepted.IsSuccessStatusCode, await accepted.Content.ReadAsStringAsync());
                var snapshot = (await accepted.Content.ReadFromJsonAsync<GameSnapshot>())!;
                Assert.Null(snapshot.Quests!.Offer);
                var quest = Assert.Single(snapshot.Quests.Log);
                Assert.Equal(2, quest.DaysLeft);
                Assert.True(quest.ShowNew);
            }

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GameDb>();
                // A gold-star one: ItemDeliveryQuest takes the item in any quality.
                string bag = JsonSerializer.Serialize(new[] { new StackEntry { Slot = 0, ItemId = posted.ItemId + "@2", Amount = 2 } });
                await db.PlayerStates.ExecuteUpdateAsync(s => s.SetProperty(p => p.InventoryJson, bag));
            }
            Assert.False((await Post("/api/game/quests/turnin", new QuestTurnInRequest(Guid.NewGuid(),
                posted.Target == "Gus" ? "Pam" : "Gus", 0))).IsSuccessStatusCode);
            using var turnedIn = await Post("/api/game/quests/turnin", new QuestTurnInRequest(Guid.NewGuid(), posted.Target, 0));
            Assert.True(turnedIn.IsSuccessStatusCode, await turnedIn.Content.ReadAsStringAsync());
            var done = (await turnedIn.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(posted.Target, done.QuestTurnIn!.Npc);
            Assert.Equal(1, Assert.Single(done.Inventory).Amount);
            var completed = Assert.Single(done.Quests!.Log);
            Assert.True(completed.Completed);
            Assert.Equal(posted.Reward, completed.MoneyReward);

            using var claimed = await Post("/api/game/quests/claim", new QuestRequest(Guid.NewGuid(), completed.Id.ToString()));
            var paid = (await claimed.Content.ReadFromJsonAsync<GameSnapshot>())!;
            Assert.Equal(done.Money + posted.Reward, paid.Money);
            Assert.Empty(paid.Quests!.Log);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path)!;
}
