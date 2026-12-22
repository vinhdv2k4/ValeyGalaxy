using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Quests as the original has them: Help Wanted, the story quests of Data/Quests and special orders.</summary>
[Collection("Database")]
public sealed class QuestParityTests
{
    private static readonly string[] Rare = ["Wizard", "Clint"];

    private static QuestContext Context(int seed, int day, int deepestMine, bool wizard) =>
        new(seed, day, 1, "spring", 10, Rare, deepestMine, 0, 0, 0, WizardMet: wizard, CcVault: false, KnowsFurnace: false,
            ItemIdOf: index => ObjectItemIds.ForIndex(index));

    [Fact]
    public void DuggiesAreTheWizardsConcern()
    {
        bool found = false;
        for (int seed = 0; seed < 4000 && !found; seed++)
        {
            var quest = DailyQuestGenerator.QuestOfTheDay(Context(seed, 10, 35, true));
            if (quest?.Monster != "Duggy") continue;
            found = true;
            Assert.Equal("Wizard", quest.Target);
            Assert.Equal("SlayMonsterQuest.cs.13752", quest.Description[0].Key);
            var unknown = DailyQuestGenerator.QuestOfTheDay(Context(seed, 10, 35, false))!;
            Assert.Equal("Lewis", unknown.Target);
            Assert.Equal("SlayMonsterQuest.cs.13764", unknown.Description[0].Key);
        }
        Assert.True(found);
    }

    [Fact]
    public void ADailyQuestCancelledTheSameDayCanBeTakenAgain()
    {
        DailyQuest Posting() => new() { Id = Guid.NewGuid(), Kind = QuestKinds.Monster, Monster = "Bug", Number = 2, Target = "Lewis" };
        var progress = new PlayerProgress { QuestBoard = new QuestBoardState { Day = 10, Offer = Posting() } };
        Assert.Null(QuestJournal.Accept(progress, 10));
        QuestJournal.OnMonsterKilled(progress, "Bug");
        Assert.Null(QuestJournal.Cancel(progress, progress.Quests[0].Id, 10));
        Assert.Empty(progress.Quests);
        Assert.Null(QuestJournal.Accept(progress, 10));
        Assert.Equal(1, Assert.Single(progress.Quests).Progress);
        // The next day it is gone for good.
        progress.QuestBoard = new QuestBoardState { Day = 11, Offer = Posting() };
        Assert.Null(QuestJournal.Cancel(progress, progress.Quests[0].Id, 11));
        Assert.False(progress.QuestBoard.Accepted);
        Assert.Null(QuestJournal.Accept(progress, 11));
    }

    [Fact]
    public void StoryQuestsFollowEachOtherAndCountOnlyWhenOpen()
    {
        var progress = new PlayerProgress { CraftCounts = { ["Scarecrow"] = 2 } };
        Assert.False(StoryQuests.Count(progress, StoryQuests.GettingStarted, 1, 3));
        StoryQuests.Begin(progress, StoryQuests.GettingStarted, 3);
        Assert.Null(StoryQuests.Begin(progress, StoryQuests.GettingStarted, 4)); // never given twice
        Assert.True(StoryQuests.Count(progress, StoryQuests.GettingStarted, 1, 5));
        var log = progress.StoryQuests!.Log;
        Assert.Equal([6, 7, 8], log.Select(quest => quest.Id).ToArray());
        Assert.Equal(100, log[0].MoneyReward);
        Assert.Equal(2, log[2].CraftedBefore);
        Assert.Equal(28, StoryQuests.Townspeople.Length);
        Assert.Equal(2, StoryQuests.Greeted(progress));
        // Data/Quests field 8.
        Assert.False(StoryQuests.All[StoryQuests.SlayTenSlimes].CanCancel);
        Assert.True(StoryQuests.All[StoryQuests.Introductions].CanCancel);
        // A quest without gold leaves the journal.
        StoryQuests.Begin(progress, StoryQuests.SlayTenSlimes, 6);
        for (int kill = 0; kill < 10; kill++) StoryQuests.Count(progress, StoryQuests.SlayTenSlimes, 1, 7);
        Assert.DoesNotContain(log, quest => quest.Id == StoryQuests.SlayTenSlimes);
        Assert.Contains(log, quest => quest.Id == StoryQuests.EnterTheGuild);
    }

    [Fact]
    public void TwoOrdersAreOfferedAWeekFromThoseThatFit()
    {
        int Price(int index) => 100;
        for (int seed = 0; seed < 300; seed++)
            for (int week = 8; week < 24; week++)
            {
                int monday = week * 7 + 1;
                var date = new DailyEvents.FarmDate(monday);
                var state = new SpecialOrderState { Completed = { "Willy", "Gus" }, Active = { new SpecialOrder { Key = "Robin2" } } };
                var offers = SpecialOrders.Offer(state, seed, monday, _ => true, Price);
                Assert.Equal(2, offers.Select(offer => offer.Key).Distinct().Count());
                foreach (var offer in offers)
                {
                    var info = SpecialOrders.All[offer.Key];
                    Assert.True(SpecialOrders.InSeason(info, date.Season), offer.Key);
                    Assert.NotEqual("Willy", offer.Key); // done and not repeatable
                    Assert.NotEqual("Gus", offer.Key);   // done: only when nothing new is left
                    Assert.NotEqual("Robin2", offer.Key); // running
                    if (info.Weeks == 4) Assert.True(date.DayOfSeason < 16);
                    Assert.Equal(info.Weeks == 4 ? monday - date.DayOfSeason + 29 : monday + info.Weeks * 7, offer.DueDay);
                    if (offer.Key == "Lewis") Assert.Equal(5000, offer.Money);
                    if (offer.Key == "Demetrius") Assert.Equal(1000, offer.Money);
                }
            }
    }

    [Fact]
    public void OrdersCountWhatTheyAskForAndFailWithTheirItemsReturned()
    {
        var progress = new PlayerProgress { SpecialOrders = new SpecialOrderState() };
        SpecialOrder Take(string key, int item = -1, int choice = 0)
        {
            var order = new SpecialOrder { Key = key, Item = item, Choice = choice, DueDay = 71, AcceptedDay = 64, Counts = new int[SpecialOrders.All[key].Objectives.Length] };
            progress.SpecialOrders!.Active.Add(order);
            return order;
        }
        var pierre = Take("Pierre");
        SpecialOrders.Count(progress, OrderGoal.Collect, "parsnip@1", 5);
        SpecialOrders.Count(progress, OrderGoal.Collect, "parsnip@2", 40);
        Assert.Equal([25, 0], pierre.Counts);
        pierre.Donated.Add(new StackEntry { ItemId = "parsnip@2", Amount = 24 });
        SpecialOrders.CountDonations(pierre);
        Assert.False(SpecialOrders.CheckCompletion(progress, pierre));
        var pam = Take("Pam");
        Assert.True(SpecialOrders.All["Pam"].Objectives[0].Accepts(pam, "object_350#potato"));
        Assert.True(SpecialOrders.All["Pam"].Objectives[0].Accepts(pam, "object_350#object_192"));
        Assert.False(SpecialOrders.All["Pam"].Objectives[0].Accepts(pam, "object_350#parsnip"));
        var clint = Take("Clint");
        SpecialOrders.Count(progress, OrderGoal.Slay, "Frost Bat", 49);
        SpecialOrders.Count(progress, OrderGoal.Slay, "Haunted Skull", 9);
        Assert.False(clint.Complete);
        SpecialOrders.Count(progress, OrderGoal.Slay, "Iridium Bat", 1);
        Assert.True(clint.Complete);
        Assert.Contains("Clint", progress.SpecialOrders!.Completed);
        SpecialOrders.Expire(progress, 71);
        Assert.Same(clint, Assert.Single(progress.SpecialOrders.Active)); // its gold still waits
        var returned = Assert.Single(progress.SpecialOrders.Returned);
        Assert.Equal(("parsnip@2", 24), (returned.ItemId, returned.Amount));
        Assert.Equal(71, progress.SpecialOrders.ReturnedDay);
    }

    [Fact]
    public async Task TheJournalFillsAsTheFarmerGoesAlong()
    {
        await using var game = await Game.Start("storyquests");
        var state = await game.State();
        Assert.Equal([9], state.Quests!.Story.Select(quest => quest.Id).ToArray());
        Assert.Equal((2, 28), (state.Quests.Story[0].Progress, state.Quests.Story[0].Total));
        await game.Do("/api/game/npc/talk", new NpcTalkRequest(Guid.NewGuid(), "Pierre"));
        Assert.Equal(3, (await game.State()).Quests!.Story[0].Progress);
        // Everyone else greeted: "How To Win Friends" follows and a gift pays 100g.
        await game.Save(state => state.MetNpcs.AddRange(StoryQuests.Townspeople.Except(state.MetNpcs).Except(["Gus"])));
        await game.Do("/api/game/npc/talk", new NpcTalkRequest(Guid.NewGuid(), "Gus"));
        state = await game.State();
        Assert.Equal([25], state.Quests!.Story.Select(quest => quest.Id).ToArray());
        await game.Bag(new StackEntry { Slot = 0, ItemId = "parsnip@1", Amount = 3 });
        state = await game.Do("/api/game/npc/gift", new NpcGiftRequest(Guid.NewGuid(), "Pierre", 0, "parsnip@1"));
        Assert.True(Assert.Single(state.Quests!.Story).Completed);
        long money = state.Money;
        var claim = new QuestRequest(Guid.NewGuid(), "story25");
        state = await game.Do("/api/game/quests/claim", claim);
        Assert.Equal(money + 100, state.Money);
        Assert.Equal(money + 100, (await game.Do("/api/game/quests/claim", claim)).Money); // the same request again
        Assert.False((await game.Post("/api/game/quests/claim", new QuestRequest(Guid.NewGuid(), "story25"))).IsSuccessStatusCode);

        // Floor 5: Marlon writes for the next morning, ten slimes, then the guild.
        await game.Save(progress => progress.DailyEvents["marlon_sword"] = 5, row => { row.GameDay = 6; row.DeepestMineFloor = 5; });
        state = await game.Do("/api/game/quests/viewed", new QuestViewedRequest(Guid.NewGuid(), []));
        Assert.Equal([17], state.Quests!.Story.Select(quest => quest.Id).ToArray());
        Assert.DoesNotContain("guildQuest", state.Quests.Letters);
        state = await game.Do("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 7));
        Assert.Contains("guildQuest", state.Quests!.Letters);
        state = await game.Do("/api/game/quests/letter", new QuestRequest(Guid.NewGuid(), "guildQuest"));
        Assert.Contains(state.Quests!.Story, quest => quest.Id == 15);
        Assert.False((await game.Post("/api/game/quests/cancel", new QuestRequest(Guid.NewGuid(), "story15"))).IsSuccessStatusCode);
        Assert.False((await game.Post("/api/game/quests/letter", new QuestRequest(Guid.NewGuid(), "guildQuest"))).IsSuccessStatusCode);
        await game.Save(progress => StoryQuests.Count(progress, 15, 10, 7));
        Assert.False((await game.Post("/api/game/quests/arrive", new QuestArrivalRequest(Guid.NewGuid(), "AdventureGuild"))).IsSuccessStatusCode);
        await game.Stand("AdventureGuild", 5, 5);
        state = await game.Do("/api/game/quests/arrive", new QuestArrivalRequest(Guid.NewGuid(), "AdventureGuild"));
        Assert.Equal([17], state.Quests!.Story.Select(quest => quest.Id).ToArray());
    }

    [Fact]
    public async Task AnOldSaveTakesWhatLiesBehindItAsDone()
    {
        await using var game = await Game.Start("oldquests");
        await game.Save(progress =>
        {
            progress.StoryQuests = null;
            progress.SpecialOrders = null;
            progress.BasicShipped["24"] = 5;
            progress.CraftCounts["Scarecrow"] = 1;
            progress.DailyEvents["marlon_sword"] = 5;
            progress.DailyEvents["wizardJunimoNote"] = 7;
            progress.DailyEvents["junimo_language"] = 8;
            progress.Milestones.Seen.Add("starter_gift");
        }, row => { row.GameDay = 60; row.DeepestMineFloor = 50; });
        var state = await game.State();
        Assert.Equal([7, 9, 18], state.Quests!.Story.Select(quest => quest.Id).Order().ToArray());
        Assert.All(state.Quests.Story, quest => Assert.Equal(0, quest.MoneyReward));
        Assert.Equal(2, state.Orders!.Offers.Length);
    }

    [Fact]
    public async Task ADropBoxOrderIsFilledPaidOnceAndFollowedByItsLetter()
    {
        await using var game = await Game.Start("droporder");
        await game.Save(progress => progress.SpecialOrders = new SpecialOrderState
        {
            OfferDay = 57, Offers = { SpecialOrders.Write(SpecialOrders.All["Willy"], 1, 57, _ => 1), SpecialOrders.Write(SpecialOrders.All["Gus"], 1, 57, _ => 1) }
        }, row => row.GameDay = 57);
        await game.Stand("Town", 62, 94);
        Assert.False((await game.Post("/api/game/orders/accept", new OrderRequest(Guid.NewGuid(), "Willy"))).IsSuccessStatusCode); // no board yet
        await game.Save(_ => { }, row => row.GameDay = 58);
        var state = await game.Do("/api/game/orders/accept", new OrderRequest(Guid.NewGuid(), "Willy"));
        Assert.False((await game.Post("/api/game/orders/accept", new OrderRequest(Guid.NewGuid(), "Gus"))).IsSuccessStatusCode); // one a week
        var order = Assert.Single(state.Orders!.Active);
        Assert.Equal(6, order.DaysLeft);

        // Bug meat that was in the bag before does not count as collected; new meat does.
        await game.Bag(new StackEntry { Slot = 0, ItemId = "object_684", Amount = 110 });
        await game.Save(progress => SpecialOrders.Count(progress, OrderGoal.Collect, "object_684", 100));
        Assert.False((await game.Post("/api/game/orders/box", new DropBoxRequest(Guid.NewGuid(), "WillyBarrel", "place", 0))).IsSuccessStatusCode); // too far
        await game.Stand("Beach", 37, 34);
        state = await game.Do("/api/game/orders/box", new DropBoxRequest(Guid.NewGuid(), "WillyBarrel", "place", 0));
        Assert.Equal(100, Assert.Single(state.Orders!.Active[0].Donated).Amount);
        Assert.False(state.Orders.Active[0].Complete); // the box is still open
        state = await game.Do("/api/game/orders/box", new DropBoxRequest(Guid.NewGuid(), "WillyBarrel", "take", 0, 1));
        Assert.Equal([100, 99], state.Orders!.Active[0].Objectives.Select(objective => objective.Count).ToArray());
        await game.Do("/api/game/orders/box", new DropBoxRequest(Guid.NewGuid(), "WillyBarrel", "confirm", 0));
        await game.Do("/api/game/orders/box", new DropBoxRequest(Guid.NewGuid(), "WillyBarrel", "place", 0));
        state = await game.Do("/api/game/orders/box", new DropBoxRequest(Guid.NewGuid(), "WillyBarrel", "confirm", 0));
        order = Assert.Single(state.Orders!.Active);
        Assert.True(order.Complete);
        long money = state.Money;
        state = await game.Do("/api/game/quests/claim", new QuestRequest(Guid.NewGuid(), order.Id));
        Assert.Equal(money + 3000, state.Money);
        Assert.Empty(state.Orders!.Active);
        Assert.False((await game.Post("/api/game/quests/claim", new QuestRequest(Guid.NewGuid(), order.Id))).IsSuccessStatusCode);
        state = await game.Do("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 59));
        Assert.Contains("willyBugWadCutscene", state.Quests!.Letters);
        state = await game.Do("/api/game/quests/letter", new QuestRequest(Guid.NewGuid(), "willyBugWadCutscene"));
        Assert.Contains("Quality Bobber", state.Crafting!.Known);
        Assert.Equal(1, (await game.Progress()).HelpWantedCompleted);
    }

    [Fact]
    public async Task AnOrderIsHandedOverAndItsItemVanishesOvernight()
    {
        await using var game = await Game.Start("wizardorder");
        await game.Save(progress => progress.SpecialOrders = new SpecialOrderState
        {
            OfferDay = 57, Accepted = true,
            Active = { new SpecialOrder { Key = "Wizard", Money = 2500, DueDay = 64, AcceptedDay = 58, Counts = new int[1] } }
        }, row => row.GameDay = 58);
        await game.Bag(new StackEntry { Slot = 0, ItemId = "object_875", Amount = 2 });
        Assert.False((await game.Post("/api/game/orders/deliver", new QuestTurnInRequest(Guid.NewGuid(), "Lewis", 0))).IsSuccessStatusCode);
        var state = await game.Do("/api/game/orders/deliver", new QuestTurnInRequest(Guid.NewGuid(), "Wizard", 0));
        Assert.True(Assert.Single(state.Orders!.Active).Complete);
        Assert.Contains(state.Inventory, stack => stack.ItemId == "object_875");
        state = await game.Do("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 59));
        Assert.DoesNotContain(state.Inventory, stack => stack.ItemId == "object_875");
        Assert.Contains("WizardReward2", state.Quests!.Letters);
    }

    [Fact]
    public async Task AShippingOrderCountsAtNightAndAFailedOneReturnsItsThings()
    {
        await using var game = await Game.Start("shiporder");
        await game.Save(progress => progress.SpecialOrders = new SpecialOrderState
        {
            OfferDay = 57, Accepted = true,
            Active =
            {
                new SpecialOrder { Key = "Lewis", Item = 276, Money = 16000, DueDay = 85, AcceptedDay = 58, Counts = [100, 40] },
                new SpecialOrder { Key = "Linus", Money = 500, DueDay = 64, AcceptedDay = 58, Counts = [20, 4], Donated = { new StackEntry { ItemId = "object_168", Amount = 4 } } }
            }
        }, row => { row.GameDay = 63; row.ShippingJson = JsonSerializer.Serialize(new[] { new ShippingEntry("object_276@1", 60, 100) }); });
        var state = await game.Do("/api/game/day/advance", new AdvanceDayRequest(Guid.NewGuid(), 64));
        Assert.True(Assert.Single(state.Orders!.Active).Complete);
        Assert.True(state.Orders.NewReturned);
        Assert.False(state.Orders.Accepted); // a new week
        Assert.DoesNotContain("MSB_Lewis", state.Quests!.Letters); // sent for tomorrow
        Assert.False((await game.Post("/api/game/orders/returned", new DropBoxRequest(Guid.NewGuid(), null, null, 0))).IsSuccessStatusCode);
        await game.Stand("ManorHouse", 4, 6);
        state = await game.Do("/api/game/orders/returned", new DropBoxRequest(Guid.NewGuid(), null, null, 0));
        Assert.Empty(state.Orders!.Returned);
        Assert.Contains(state.Inventory, stack => stack.ItemId == "object_168" && stack.Amount == 4);
    }

    [Fact]
    public async Task MrQisHuntGoesFromBoxToBox()
    {
        await using var game = await Game.Start("qihunt");
        await game.Bag(new StackEntry { Slot = 0, ItemId = "object_787", Amount = 1 }, new StackEntry { Slot = 1, ItemId = "object_394", Amount = 1 },
            new StackEntry { Slot = 2, ItemId = "object_284", Amount = 6 }, new StackEntry { Slot = 3, ItemId = "object_284@2", Amount = 6 },
            new StackEntry { Slot = 4, ItemId = "object_768", Amount = 1 });
        async Task Step(string id, string location, int x, int y, int slot, int quest)
        {
            Assert.False((await game.Post("/api/game/quests/qi", new QuestTurnInRequest(Guid.NewGuid(), id, slot))).IsSuccessStatusCode);
            await game.Stand(location, x, y);
            var after = await game.Do("/api/game/quests/qi", new QuestTurnInRequest(Guid.NewGuid(), id, slot));
            Assert.Equal(quest == 0 ? [9] : [9, quest], after.Quests!.Story.Select(entry => entry.Id).ToArray());
        }
        await Step("tunnel", "Tunnel", 16, 6, 0, 2);
        await Step("railroad", "Railroad", 45, 41, 1, 3);
        await Step("fridge", "ManorHouse", 9, 5, -1, 4);
        await Step("dragon", "Desert", 10, 37, 4, 5);
        await Step("lumber", "Farm", 67, 16, -1, 0);
        var bag = (await game.State()).Inventory;
        Assert.Equal(2, bag.Where(stack => stack.ItemId.StartsWith("object_284", StringComparison.Ordinal)).Sum(stack => stack.Amount));
        Assert.Contains("hasClubCard", (await game.Progress()).Milestones.Seen);
    }

    [Fact]
    public async Task ALetterQuestTakesAnyQualityAndCanBeCancelled()
    {
        await using var game = await Game.Start("letterquest");
        await game.Save(progress => progress.DailyEvents["spring_19_1"] = 19, row => row.GameDay = 20);
        await game.Bag(new StackEntry { Slot = 0, ItemId = "cauliflower@1", Amount = 1 });
        var state = await game.Do("/api/game/quests/cancel", new QuestRequest(Guid.NewGuid(), "spring_19_1"));
        Assert.Contains("spring_19_1", state.Quests!.Dropped);
        var deliver = new DailyEventRequest(Guid.NewGuid(), "spring_19_1", "deliver", 20, Npc: "Jodi", Slot: 0);
        Assert.False((await game.Post("/api/game/events/action", deliver)).IsSuccessStatusCode);
        await game.Save(progress => progress.StoryQuests!.Dropped.Clear());
        state = await game.Do("/api/game/events/action", deliver with { RequestId = Guid.NewGuid() });
        Assert.Equal(350, Assert.Single(state.Quests!.LetterRewards).Gold);
        Assert.False((await game.Post("/api/game/quests/cancel", new QuestRequest(Guid.NewGuid(), "spring_19_1"))).IsSuccessStatusCode);
    }

    [Fact]
    public void TheSecondYearHasItsOwnLetters()
    {
        var calendar = GameStateEndpoints.EventCalendar.Value;
        int[] quests = calendar.Events.Where(entry => entry.kind == "mail" && int.TryParse(entry.quest, out int id) && id >= 115)
            .Select(entry => int.Parse(entry.quest)).Order().ToArray();
        Assert.Equal(Enumerable.Range(115, 11).ToArray(), quests);
        var apricot = calendar.Find("spring_6_2")!;
        Assert.False(calendar.IsAvailable(apricot, new DailyEvents.FarmDate(6), _ => 0));
        Assert.True(calendar.IsAvailable(apricot, new DailyEvents.FarmDate(118), _ => 0));
    }

    /// <summary>A server with one signed-in farmer whose save the test can write to.</summary>
    [Fact]
    public void SecretNotesTurnUpLessAndLessAndNeverTwice()
    {
        int[] all = Enumerable.Range(1, GameStateEndpoints.SecretNoteCount).ToArray();
        int Found(int[] seen, int[] carried, bool qi, out HashSet<int> notes)
        {
            var random = new Random(5);
            notes = new();
            int count = 0;
            for (int i = 0; i < 20000; i++)
                if (GameStateEndpoints.NextSecretNote(seen, carried, qi, random) is int note and > 0) { count++; notes.Add(note); }
            return count;
        }
        Assert.InRange(Found([], [], false, out var fresh), 15600, 16400); // 80%
        Assert.Equal(all.Where(note => note != 10), fresh.Order()); // 10 waits for Mr. Qi's letter
        Found([], [1, 2], true, out var other);
        Assert.Equal(all.Where(note => note > 2), other.Order());
        Assert.InRange(Found(all[..24], [], true, out var last), 2200, 2600); // 12%
        Assert.Equal([25], last);
        Assert.Equal(0, Found(all, [], true, out _));
    }

    [Fact]
    public async Task ASecretNoteIsReadOnceAndItsTreasureDugUpOnce()
    {
        await using var game = await Game.Start("secretnotes");
        await game.Save(progress => progress.GroundHoed.Clear(), row => row.GameDay = 40);
        await game.Bag(new StackEntry { Slot = 0, ItemId = "object_79#16", Amount = 1 }, new StackEntry { Slot = 1, ItemId = "object_79#5", Amount = 1 },
            new StackEntry { Slot = 2, ItemId = "object_79#23", Amount = 1 }, new StackEntry { Slot = 3, ItemId = "hoe", Amount = 1 });
        await game.Stand("Railroad", 12, 39);
        var dig = new GroundHoeRequest(Guid.NewGuid(), "Railroad", 0, [new FarmTileRef(12, 38)]);
        var state = await game.Do("/api/game/ground/hoe", dig);
        Assert.DoesNotContain((await game.Progress()).FruitTreeDrops, drop => drop.ItemId == "object_166"); // not read yet
        var read = new SecretNoteRequest(Guid.NewGuid(), 0);
        await game.Do("/api/game/notes/read", read);
        state = await game.Do("/api/game/notes/read", read); // the same request again
        Assert.Equal([16], state.SecretNotes);
        Assert.DoesNotContain(state.Inventory, stack => stack.ItemId == "object_79#16");
        Assert.False((await game.Post("/api/game/notes/read", new SecretNoteRequest(Guid.NewGuid(), 0))).IsSuccessStatusCode);
        for (int day = 0; day < 2; day++)
        {
            await game.Save(progress => progress.GroundHoed.Clear());
            await game.Do("/api/game/ground/hoe", dig with { RequestId = Guid.NewGuid() });
        }
        Assert.Equal(1, Assert.Single((await game.Progress()).FruitTreeDrops, drop => drop.ItemId == "object_166").Amount);
        // Note 5 tells what Pam loves; 23 begins "Strange Note", which the bear ends.
        await game.Do("/api/game/notes/read", new SecretNoteRequest(Guid.NewGuid(), 1));
        Assert.Contains(208, (await game.Progress()).GiftedItems["Pam"]);
        state = await game.Do("/api/game/notes/read", new SecretNoteRequest(Guid.NewGuid(), 2));
        Assert.Contains(state.Quests!.Story, quest => quest.Id == StoryQuests.StrangeNote);
        await game.Stand("Woods", 20, 20);
        var bear = new MilestoneRequest(Guid.NewGuid(), "complete", "2120303", 40, 1000, "Woods");
        Assert.False((await game.Post("/api/game/milestones", bear)).IsSuccessStatusCode); // no syrup
        await game.Bag(new StackEntry { Slot = 0, ItemId = "object_724", Amount = 2 });
        state = await game.Do("/api/game/milestones", bear with { RequestId = Guid.NewGuid() });
        Assert.Equal(1, Assert.Single(state.Inventory).Amount);
        Assert.DoesNotContain(state.Quests!.Story, quest => quest.Id == StoryQuests.StrangeNote);
        state = await game.Do("/api/game/milestones", bear with { RequestId = Guid.NewGuid() });
        Assert.Equal(1, Assert.Single(state.Inventory).Amount);
    }

    [Fact]
    public async Task TheSecretsOfTheTownAnswerOnceInTheirPlaceAndTime()
    {
        await using var game = await Game.Start("townsecrets");
        await game.Save(progress => progress.SecretNotesSeen = [19, 20, 21], row => row.GameDay = 28);
        SecretNoteRequest Look(string secret, int minute = 700) => new(Guid.NewGuid(), Secret: secret, Minute: minute);
        const string path = "/api/game/notes/secret";
        Assert.False((await game.Post(path, Look("lewis"))).IsSuccessStatusCode); // far away
        await game.Stand("Town", 57, 82);
        await game.Do(path, Look("lewis"));
        var state = await game.Do(path, Look("lewis"));
        Assert.Equal(1, Assert.Single(state.Inventory, stack => stack.ItemId == "big_craftable_164").Amount);
        await game.Stand("Town", 105, 52);
        Assert.False((await game.Post(path, Look("charm"))).IsSuccessStatusCode); // no foot
        await game.Bag(new StackEntry { Slot = 0, ItemId = "object_446@2", Amount = 2 });
        double luck = (await game.State()).DailyLuck;
        await game.Do(path, Look("charm"));
        state = await game.Do(path, Look("charm"));
        Assert.Equal(1, Assert.Single(state.Inventory).Amount);
        Assert.Equal(luck + 0.025, state.DailyLuck, 6);
        await game.Stand("Town", 20, 9);
        Assert.False((await game.Post(path, Look("plush", 730))).IsSuccessStatusCode);
        state = await game.Do(path, Look("plush", 725));
        Assert.Contains(state.Inventory, stack => stack.ItemId == "furniture_1733");
        // The Stone Junimo stands behind the community center.
        Assert.Contains(state.PlacedObjects, item => item.ItemId == "big_craftable_55" && item.Location == "Town" && item.X == 57 && item.Y == 16);
    }

    [Fact]
    public async Task CarolinesNecklaceIsCaughtOnceAndGivenBackOnce()
    {
        await using var game = await Game.Start("necklace");
        await game.Save(progress => progress.SecretNotesSeen = [25], row => row.GameDay = 10);
        await game.Bag(new StackEntry { Slot = 0, ItemId = "fishing_rod", Amount = 1 });
        await game.Stand("Railroad", 20, 40);
        using (var cast = await game.Post("/api/game/fish/start", new StartFishingRequest("Railroad", 20, 43, 2, 700)))
        {
            Assert.True(cast.IsSuccessStatusCode, await cast.Content.ReadAsStringAsync());
            Assert.Equal("object_191", (await cast.Content.ReadFromJsonAsync<FishingAttemptResponse>())!.FishItemId);
        }
        var state = await game.State();
        Assert.Contains(state.Inventory, stack => stack.ItemId == "object_191");
        Assert.DoesNotContain(state.Quests!.Story, quest => quest.Id >= 128); // secret quests
        Assert.False(ShippingRules.CanShip("object_191"));
        await game.Stand("SeedShop", 20, 20);
        await game.Do("/api/game/npc/talk", new NpcTalkRequest(Guid.NewGuid(), "Abigail"));
        Assert.False((await game.Post("/api/game/notes/necklace", new QuestTurnInRequest(Guid.NewGuid(), "Lewis", 0))).IsSuccessStatusCode);
        state = await game.Do("/api/game/notes/necklace", new QuestTurnInRequest(Guid.NewGuid(), "Abigail", 0));
        Assert.DoesNotContain(state.Inventory, stack => stack.ItemId == "object_191");
        var progress = await game.Progress();
        Assert.Equal(120, progress.FriendshipPoints["Abigail"]); // 20 for the talk
        Assert.DoesNotContain(progress.StoryQuests!.Log, quest => quest.Id >= 128);
        await game.Bag(new StackEntry { Slot = 0, ItemId = "object_191", Amount = 1 });
        Assert.False((await game.Post("/api/game/notes/necklace", new QuestTurnInRequest(Guid.NewGuid(), "Caroline", 0))).IsSuccessStatusCode);
    }

    [Fact]
    public async Task StaircasesGoDownInTheSkullCavernToo()
    {
        await using var game = await Game.Start("staircases");
        await game.Bag(new StackEntry { Slot = 0, ItemId = "big_craftable_71", Amount = 5 });
        ObjectActionRequest Use(string floor) => new(Guid.NewGuid(), null, null, 700, floor);
        foreach (var (floor, works) in new[] { ("5", true), ("120", false), ("121", true), ("219", true), ("77377", false) })
        {
            await game.Stand(floor, 5, 5);
            Assert.Equal(works, (await game.Post("/api/game/objects/staircase", Use(floor))).IsSuccessStatusCode);
        }
        Assert.Equal(2, Assert.Single((await game.State()).Inventory).Amount);
    }

    [Fact]
    public void TheFishingChannelShowsTheSeasonsFish()
    {
        var spring = FishLocations.Show("spring", index => "fish_" + index);
        Assert.NotEmpty(spring);
        Assert.Equal(spring.Length, spring.Select(entry => entry.ItemId).Distinct().Count());
        Assert.NotEqual(spring.Select(entry => entry.ItemId), FishLocations.Show("winter", index => "fish_" + index).Select(entry => entry.ItemId));
    }

    private sealed class Game : IAsyncDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "doan-quest-parity-" + Guid.NewGuid().ToString("N"));
        private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory = null!;
        private HttpClient client = null!;

        internal static async Task<Game> Start(string name)
        {
            var game = new Game();
            Directory.CreateDirectory(game.directory);
            game.factory = DatabaseTestServer.Create(Path.Combine(game.directory, "quest.db"), "QuestParitySecret_2026_LongEnough!");
            game.client = game.factory.CreateClient();
            using var register = await game.client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(name, name + "@example.com", "Password123!", "Password123!"));
            game.client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await register.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
            await game.State();
            return game;
        }

        internal async Task<GameSnapshot> State() => (await client.GetFromJsonAsync<GameSnapshot>("/api/game/state"))!;
        internal Task<HttpResponseMessage> Post(string path, object body) => client.PostAsJsonAsync(path, body);
        internal async Task Stand(string location, int x, int y) =>
            (await Post("/api/world/presence/sync", new WorldPlayerSyncRequest(x + 0.5f, -y - 0.5f, 0, 1, location))).EnsureSuccessStatusCode();

        internal async Task<GameSnapshot> Do(string path, object body)
        {
            using var answer = await Post(path, body);
            Assert.True(answer.IsSuccessStatusCode, path + ": " + await answer.Content.ReadAsStringAsync());
            return (await answer.Content.ReadFromJsonAsync<GameSnapshot>())!;
        }

        internal async Task<PlayerProgress> Progress()
        {
            using var scope = factory.Services.CreateScope();
            return PlayerProgress.FromJson((await scope.ServiceProvider.GetRequiredService<GameDb>().PlayerStates.AsNoTracking().SingleAsync()).ProgressJson);
        }

        internal async Task Save(Action<PlayerProgress> change, Action<PlayerState>? row = null)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDb>();
            var state = await db.PlayerStates.SingleAsync();
            var progress = PlayerProgress.FromJson(state.ProgressJson);
            change(progress);
            state.ProgressJson = JsonSerializer.Serialize(progress);
            row?.Invoke(state);
            await db.SaveChangesAsync();
        }

        internal Task Bag(params StackEntry[] stacks) => Save(_ => { }, row => row.InventoryJson = JsonSerializer.Serialize(stacks));

        public async ValueTask DisposeAsync()
        {
            // Presence is process-wide: the farmer must not be seen by the next test in a busy place.
            await Stand("BugLand", 1, 1);
            client.Dispose();
            await factory.DisposeAsync();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }
}
