/// <summary>
/// The quest log: the Help Wanted board in Town (Billboard with dailyQuest), turning quests in to
/// villagers, the journal's reward box and cancel button, and the monster kills slay quests count.
/// </summary>
public static partial class GameStateEndpoints
{
    // The Help Wanted board beside the town calendar (CalendarBillboard.QuestBoardTileX).
    private const int HelpWantedX = 42, HelpWantedY = 56;
    private const int MaxMonsterKillsPerDay = 600;
    private const int ConversationFriendship = 20;
    // Farmer skill indices: foraging 2, mining 3.
    private const int QuestForagingSkill = 2, QuestMiningSkill = 3;

    // Villagers a delivery may be addressed to, in Data/NPCDispositions order.
    private static readonly string[] QuestVillagers =
    {
        "Abigail", "Alex", "Caroline", "Clint", "Demetrius", "Elliott", "Emily", "Evelyn", "George", "Gus",
        "Haley", "Harvey", "Jodi", "Kent", "Leah", "Lewis", "Linus", "Marnie", "Maru", "Pam", "Penny", "Pierre",
        "Robin", "Sam", "Sebastian", "Shane", "Willy", "Wizard", "Sandy"
    };

    private static void MapQuests(WebApplication app)
    {
        app.MapPost("/api/game/quests/accept", async (HttpRequest request, QuestRequest input, GameDb db,
            IItemCatalog catalog) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            return await Change(request, db, input.RequestId, doc =>
            {
                if (!WorldSessionEndpoints.IsPlayerNear(userId.Value, "Town", HelpWantedX, HelpWantedY, 4f))
                    return "Hãy đứng trước bảng thông báo.";
                EnsureQuestBoard(doc, catalog);
                return QuestJournal.Accept(doc.Progress, doc.GameDay);
            });
        });

        app.MapPost("/api/game/quests/turnin", async (HttpRequest request, QuestTurnInRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => TurnInQuest(doc, db, input)));

        app.MapPost("/api/game/quests/claim", async (HttpRequest request, QuestRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ClaimQuestReward(doc, input.Quest)));

        app.MapPost("/api/game/quests/cancel", async (HttpRequest request, QuestRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => CancelQuest(doc, input.Quest)));

        app.MapPost("/api/game/quests/viewed", async (HttpRequest request, QuestViewedRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                QuestJournal.MarkViewed(doc.Progress, input.Keys ?? []);
                return null;
            }));

        app.MapPost("/api/game/npc/talk", async (HttpRequest request, NpcTalkRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                string? npc = input.Npc;
                if (string.IsNullOrWhiteSpace(npc) || !NpcGiftTastes.IsKnownNpc(npc)) return "Nhân vật không hợp lệ.";
                if (NpcWhereabouts.AbsenceReason(doc.UserId, doc.GameDay, npc) is string away) return away;
                // Krobus only introduces himself the first time (NPC.cs.3990): no chat, no points.
                bool introduction = npc == "Krobus" && !HasMet(doc, db, npc);
                Meet(doc, npc);
                if (introduction) return null;
                // NPC.grantConversationFriendship: 20 points for the first chat of the day.
                if (doc.Progress.TalkedOn.GetValueOrDefault(npc) != doc.GameDay)
                {
                    doc.Progress.TalkedOn[npc] = doc.GameDay;
                    AdjustFriendship(doc, db, npc, ConversationFriendship);
                }
                // At 8 hearts the villager hands grandpa's keepsake over (GrandpaSecret).
                OfferKeepsake(doc, db, npc);
                return null;
            }));

        app.MapPost("/api/game/mine/kill", async (HttpRequest request, MonsterKillRequest input, GameDb db,
            IItemCatalog items) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            return await Change(request, db, input.RequestId, doc => MonsterKilled(db, doc, items, input));
        });
    }

    private static QuestContext QuestContextFor(StateDocument doc, IItemCatalog? catalog)
    {
        var date = new DailyEvents.FarmDate(doc.GameDay);
        var known = KnownCookingRecipes(doc);
        int Level(int skill) => GameProgression.LevelFromExperience(doc.SkillExperience[skill]);
        return new QuestContext(
            QuestJournal.SeedFor(doc.UserId), doc.GameDay, date.Year, date.Season, date.DayOfSeason,
            MetVillagers(doc), doc.DeepestMineFloor,
            Level(FishingSkill), Level(QuestMiningSkill), Level(QuestForagingSkill),
            // hasOrWillReceiveMail("wizardJunimoNote"), or a Joja member, who never gets that letter.
            WizardMet: doc.Progress.DailyEvents.ContainsKey("wizardJunimoNote") || IsJojaMember(doc),
            CcVault: doc.Progress.Milestones.Rooms.Contains("vault"),
            // Clint mails the furnace blueprint the day after the first copper ore.
            KnowsFurnace: doc.Progress.Milestones.Seen.Contains("furnace_blueprint") ||
                          doc.Progress.CraftedRecipes.Contains("Furnace"),
            ItemIdOf: index => catalog != null && catalog.TryGet("fish_" + index, out _)
                ? "fish_" + index : ObjectItemIds.ForIndex(index))
        {
            CookingRecipes = CookingRecipeBook.Every.Where(recipe => known.Contains(recipe.Name)).ToArray()
        };
    }

    /// <summary>
    /// ItemDeliveryQuest.GetValidTargetList: the villagers in Farmer.friendshipData, in the order the
    /// farmer met them. Sandy counts once the farmer has met her in the desert (event 67).
    /// </summary>
    private static string[] MetVillagers(StateDocument doc) =>
        doc.Progress.MetNpcs.Concat(doc.Progress.FriendshipPoints.Keys).Distinct(StringComparer.Ordinal)
            .Where(name => QuestVillagers.Contains(name)).ToArray();

    private static void EnsureQuestBoard(StateDocument doc, IItemCatalog? catalog) =>
        QuestJournal.EnsureBoard(doc.Progress, doc.GameDay, () => QuestContextFor(doc, catalog));

    /// <summary>NPC.checkAction → Farmer.checkForQuestComplete with the item in hand.</summary>
    private static string? TurnInQuest(StateDocument doc, GameDb db, QuestTurnInRequest input)
    {
        if (string.IsNullOrWhiteSpace(input.Npc) || input.Npc.Length > 32) return "Nhân vật không hợp lệ.";
        var held = input.Slot >= 0 ? doc.Inventory.Find(stack => stack.Slot == input.Slot && stack.Amount > 0) : null;
        var quest = QuestJournal.TurnInFor(doc.Progress, input.Npc, held?.ItemId);
        if (quest == null) return "Không có nhiệm vụ nào để trả cho người này.";
        if (quest.Kind == QuestKinds.Delivery)
        {
            if (held == null || held.Amount < quest.Number) return $"Chưa đủ đâu... cần {quest.Number} cái.";
            held.Amount -= quest.Number;
            if (held.Amount == 0) doc.Inventory.Remove(held);
            Meet(doc, quest.Target);
            AdjustFriendship(doc, db, quest.Target, QuestJournal.DeliveryFriendship);
        }
        QuestJournal.Complete(doc.Progress, quest);
        doc.QuestTurnIn = new QuestTurnIn(quest.Target, quest.TargetMessage.ToArray());
        return null;
    }

    /// <summary>QuestLog's reward box: Help Wanted gold, or the gold a letter's quest promised.</summary>
    private static string? ClaimQuestReward(StateDocument doc, string? key)
    {
        long gold;
        if (Guid.TryParse(key, out Guid id)) gold = QuestJournal.Claim(doc.Progress, id);
        else if (doc.Progress.StoryQuests?.Log.Find(quest => StoryKey(quest.Id) == key && quest.Completed) is { } story)
        {
            gold = story.MoneyReward;
            doc.Progress.StoryQuests.Log.Remove(story);
        }
        else if (doc.Progress.SpecialOrders?.Active.Find(order => "order/" + order.Id == key && order.Complete) is { } special)
        {
            gold = special.Money;
            doc.Progress.SpecialOrders.Active.Remove(special);
        }
        else if (key != null && doc.Progress.LetterQuestRewards.Remove(key, out int promised)) gold = promised;
        else gold = 0;
        if (gold <= 0) return "Không có phần thưởng để nhận.";
        if (doc.Money > MoneyLimit - gold) return "Đã đạt giới hạn tiền.";
        doc.Gain(gold, MoneyReason.Quest);
        Earn(doc, gold);
        return null;
    }

    private static string StoryKey(int id) => "story" + id;

    /// <summary>
    /// QuestLog's cancel button (Quest.canBeCancelled, Data/Quests field 8): a daily quest, one of the story, a letter's,
    /// "A Winter Mystery" or the museum's. A quest whose gold waits is finished.
    /// </summary>
    private static string? CancelQuest(StateDocument doc, string? key)
    {
        const string refused = "Không thể hủy nhiệm vụ này.";
        if (string.IsNullOrEmpty(key)) return refused;
        if (Guid.TryParse(key, out Guid id)) return QuestJournal.Cancel(doc.Progress, id, doc.GameDay);
        var state = doc.Progress.StoryQuests!;
        if (state.Log.Find(quest => StoryKey(quest.Id) == key) is { } story)
        {
            if (story.Completed || !StoryQuests.All[story.Id].CanCancel) return refused;
            state.Log.Remove(story);
            return null;
        }
        if (doc.Progress.LetterQuestRewards.ContainsKey(key)) return refused;
        if (key is FindQuest or DonateQuest) return MuseumQuestOf(doc)?.Quest == key && state.Dropped.Add(key) ? null : refused;
        var letter = EventCalendar.Value.Find(key);
        return letter != null && letter.quest.Length > 0 && doc.Progress.DailyEvents.ContainsKey(key) &&
            !doc.Progress.DailyEvents.ContainsKey(key + "/delivered") && state.Dropped.Add(key) ? null : refused;
    }

    private static QuestLogStatus QuestStatusFor(StateDocument doc, IItemCatalog catalog)
    {
        var board = doc.Progress.QuestBoard.Day == doc.GameDay
            ? doc.Progress.QuestBoard
            : new QuestBoardState { Day = doc.GameDay, Offer = DailyQuestGenerator.QuestOfTheDay(QuestContextFor(doc, catalog)) };
        return new QuestLogStatus(board.Accepted ? null : board.Offer, doc.Progress.Quests.ToArray(),
            doc.Progress.QuestsViewed.ToArray(),
            doc.Progress.LetterQuestRewards.Select(pair => new LetterQuestReward(pair.Key, pair.Value)).ToArray())
        {
            // Quest.isSecretQuest: the necklace's two are not shown.
            Story = doc.Progress.StoryQuests!.Log.Where(quest => quest.Id is not (StoryQuests.NecklaceForAbigail or StoryQuests.NecklaceForCaroline)).Select(quest => new StoryQuestStatus(quest.Id, StoryKey(quest.Id), quest.Day,
                quest.Id == StoryQuests.Introductions ? StoryQuests.Greeted(doc.Progress) : quest.Progress, StoryQuests.All[quest.Id].Total,
                quest.Completed, quest.MoneyReward, StoryQuests.All[quest.Id].CanCancel)).ToArray(),
            Dropped = doc.Progress.StoryQuests.Dropped.ToArray(),
            Letters = WaitingQuestLetters(doc),
            FishingShow = doc.Progress.StoryQuests.LettersRead.Contains("pamNewChannel")
                ? FishLocations.Show(new DailyEvents.FarmDate(doc.GameDay).Season, index => OrderItemId(index, catalog)) : []
        };
    }
}

/// <summary>Monster names as Data/Monsters spells them, for the mine's monster kinds.</summary>
public static class MineMonsterNames
{
    public static string? For(string? kind, int floor) => kind switch
    {
        // Slimes are Green Slimes renamed by depth: Frost Jellies at 40-79, Sludges below.
        "GreenSlime" => floor < 40 ? "Green Slime" : floor < 80 ? "Frost Jelly" : "Sludge",
        "RedSlime" => "Sludge",
        // GreenSlime.makePrismatic.
        GameStateEndpoints.PrismaticKind => SpecialOrders.PrismaticSlime,
        "RockCrab" => "Rock Crab",
        "LavaCrab" => "Lava Crab",
        "DustSpirit" => "Dust Spirit",
        "Skeleton" => "Skeleton",
        "Ghost" => "Ghost",
        "SquidKid" => "Squid Kid",
        "Duggy" => "Duggy",
        "Serpent" => "Serpent",
        "Mummy" => "Mummy",
        "CarbonGhost" => "Carbon Ghost",
        "IridiumCrab" => "Iridium Crab",
        "BigSlime" => "Big Slime",
        "PepperRex" => "Pepper Rex",
        // Bat(level): Frost Bats at 40-79, Lava Bats at 80-170, Iridium Bats from 171; the quarry's
        // Bat(position, 77377) is a Haunted Skull.
        "Bat" => floor == 77377 ? "Haunted Skull" : floor < 40 ? "Bat" : floor < 80 ? "Frost Bat" : floor < 171 ? "Lava Bat" : "Iridium Bat",
        "FrostBat" => "Frost Bat",
        "Bug" => "Bug",
        "Grub" => "Grub",
        "Fly" => "Fly",
        "RockGolem" => "Stone Golem",
        "MetalHead" => "Metal Head",
        "ShadowBrute" => "Shadow Brute",
        "ShadowShaman" => "Shadow Shaman",
        _ => null
    };
}

public record QuestRequest(Guid RequestId, string? Quest = null);
public record QuestTurnInRequest(Guid RequestId, string? Npc, int Slot);
public record QuestViewedRequest(Guid RequestId, string[]? Keys);
public record NpcTalkRequest(Guid RequestId, string? Npc);
/// <summary>
/// A mine monster the farmer killed: its kind, the floor visit and the tile it died on, whether it
/// carried the floor's special item, and a slime's colour (0xRRGGBB, -1 for none); <c>Held</c>: a BigSlime
/// that carried a Pink Cake.
/// </summary>
public record MonsterKillRequest(Guid RequestId, int Floor, string? Kind, int Visit = 0, int TileX = 0, int TileY = 0,
    bool Special = false, int Color = -1, bool Held = false);
/// <summary>What the target says when a quest is turned in (the quest's targetMessage).</summary>
public record QuestTurnIn(string Npc, QuestText[] Message);
public record LetterQuestReward(string Id, int Gold);
public record QuestLogStatus(DailyQuest? Offer, DailyQuest[] Log, string[] Viewed, LetterQuestReward[] LetterRewards)
{
    /// <summary>The story quests in the journal (Quests/StoryQuests.cs).</summary>
    public StoryQuestStatus[] Story { get; init; } = [];
    /// <summary>Letter and museum quests cancelled.</summary>
    public string[] Dropped { get; init; } = [];
    /// <summary>Quest and order letters waiting in the mailbox, by their Data/mail key.</summary>
    public string[] Letters { get; init; } = [];
    /// <summary>The TV's fishing channel, once Pam's letter told of it.</summary>
    public FishShowEntry[] FishingShow { get; init; } = [];
}
public record StoryQuestStatus(int Id, string Key, int Day, int Progress, int Total, bool Completed, int MoneyReward, bool CanCancel);
