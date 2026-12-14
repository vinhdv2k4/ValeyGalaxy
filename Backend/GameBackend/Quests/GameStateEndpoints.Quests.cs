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
            await Change(request, db, input.RequestId, doc =>
                Guid.TryParse(input.Quest, out Guid id) ? QuestJournal.Cancel(doc.Progress, id) : "Nhiệm vụ không hợp lệ."));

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
                if (!doc.Progress.MetNpcs.Contains(npc)) doc.Progress.MetNpcs.Add(npc);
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

        app.MapPost("/api/game/mine/kill", async (HttpRequest request, MonsterKillRequest input, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            return await Change(request, db, input.RequestId, doc =>
            {
                string? monster = MineMonsterNames.For(input.Kind, input.Floor);
                if (monster == null || input.Floor < 1 || input.Floor > 120 && !IsSkullCavernFloor(input.Floor) ||
                    !WorldSessionEndpoints.IsPlayerAtLocation(userId.Value,
                        input.Floor.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                    return "Không ghi nhận được quái vật này.";
                string key = "kills/" + doc.GameDay.ToString(System.Globalization.CultureInfo.InvariantCulture);
                int killed = doc.Progress.FestivalScores.GetValueOrDefault(key);
                if (killed >= MaxMonsterKillsPerDay) return null;
                foreach (string old in doc.Progress.FestivalScores.Keys.Where(k => k.StartsWith("kills/", StringComparison.Ordinal) && k != key).ToArray())
                    doc.Progress.FestivalScores.Remove(old);
                doc.Progress.FestivalScores[key] = killed + 1;
                QuestJournal.OnMonsterKilled(doc.Progress, monster);
                return null;
            });
        });
    }

    private static QuestContext QuestContextFor(StateDocument doc, IItemCatalog? catalog)
    {
        var date = new DailyEvents.FarmDate(doc.GameDay);
        int Level(int skill) => GameProgression.LevelFromExperience(doc.SkillExperience[skill]);
        return new QuestContext(
            QuestJournal.SeedFor(doc.UserId), doc.GameDay, date.Year, date.Season, date.DayOfSeason,
            MetVillagers(doc), doc.DeepestMineFloor,
            Level(FishingSkill), Level(QuestMiningSkill), Level(QuestForagingSkill),
            WizardMet: doc.Progress.DailyEvents.ContainsKey("wizardJunimoNote"),
            CcVault: doc.Progress.Milestones.Rooms.Contains("vault"),
            // Clint mails the furnace blueprint the day after the first copper ore.
            KnowsFurnace: doc.Progress.Milestones.Seen.Contains("furnace_blueprint") ||
                          doc.Progress.CraftedRecipes.Contains("Furnace"),
            ItemIdOf: index => catalog != null && catalog.TryGet("fish_" + index, out _)
                ? "fish_" + index : ObjectItemIds.ForIndex(index))
        {
            CookingRecipes = CookingRecipeBook.Known(
                skill => skill < doc.SkillExperience.Length ? Level(skill) : 0,
                npc => doc.Progress.FriendshipPoints.GetValueOrDefault(npc))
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
        else if (key != null && doc.Progress.LetterQuestRewards.Remove(key, out int promised)) gold = promised;
        else gold = 0;
        if (gold <= 0) return "Không có phần thưởng để nhận.";
        if (doc.Money > MoneyLimit - gold) return "Đã đạt giới hạn tiền.";
        doc.Money += gold;
        Earn(doc, gold);
        return null;
    }

    private static QuestLogStatus QuestStatusFor(StateDocument doc, IItemCatalog catalog)
    {
        var board = doc.Progress.QuestBoard.Day == doc.GameDay
            ? doc.Progress.QuestBoard
            : new QuestBoardState { Day = doc.GameDay, Offer = DailyQuestGenerator.QuestOfTheDay(QuestContextFor(doc, catalog)) };
        return new QuestLogStatus(board.Accepted ? null : board.Offer, doc.Progress.Quests.ToArray(),
            doc.Progress.QuestsViewed.ToArray(),
            doc.Progress.LetterQuestRewards.Select(pair => new LetterQuestReward(pair.Key, pair.Value)).ToArray());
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
        // Bat(level): Frost Bats at 40-79, Lava Bats at 80-170, Iridium Bats from 171.
        "Bat" => floor < 40 ? "Bat" : floor < 80 ? "Frost Bat" : floor < 171 ? "Lava Bat" : "Iridium Bat",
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
public record MonsterKillRequest(Guid RequestId, int Floor, string? Kind);
/// <summary>What the target says when a quest is turned in (the quest's targetMessage).</summary>
public record QuestTurnIn(string Npc, QuestText[] Message);
public record LetterQuestReward(string Id, int Gold);
public record QuestLogStatus(DailyQuest? Offer, DailyQuest[] Log, string[] Viewed, LetterQuestReward[] LetterRewards);
