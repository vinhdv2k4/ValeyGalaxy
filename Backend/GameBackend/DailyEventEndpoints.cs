using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using DailyEvents;

public static partial class GameStateEndpoints
{
    internal static readonly Lazy<DailyEventCalendar> EventCalendar = new(() =>
        new DailyEventCalendar(JsonSerializer.Deserialize<DailyEventFile>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "DailyEvents.json")),
            new JsonSerializerOptions { IncludeFields = true }) ??
            throw new InvalidDataException("Daily event catalog is missing.")));

    private static void MapDailyEventEndpoints(WebApplication app)
    {
        _ = EventCalendar.Value;
        app.MapPost("/api/game/events/action", async (HttpRequest request, DailyEventRequest input,
            GameDb db, IItemCatalog items) =>
            await Change(request, db, input.RequestId, doc => ApplyDailyEvent(doc, input, items, db)));
    }

    private static string? ApplyDailyEvent(StateDocument doc, DailyEventRequest input, IItemCatalog items, GameDb? db = null)
    {
        var calendar = EventCalendar.Value;
        var entry = calendar.Find(input.EventId);
        if (entry == null || doc.GameDay != input.Day) return "Sự kiện hoặc ngày hiện tại không hợp lệ.";

        var date = new FarmDate(doc.GameDay);
        var progress = doc.Progress.DailyEvents;
        string key = entry.Key(date);
        bool available = calendar.IsAvailable(entry, date, completed => progress.GetValueOrDefault(completed));
        string? error;

        // The fair's booths can be played again and again: they never mark the event done.
        string? fairError = FairAction(doc, entry, input, key + "/visit/" + date.Day, items, out bool fairHandled);
        if (fairHandled) return fairError;

        switch (input.Action)
        {
            case "read" when entry.kind == "mail":
                if (progress.ContainsKey(key)) return null;
                if (!available) return "Thư chưa đến.";
                error = GrantEventItem(doc, items, entry.rewardItem);
                break;
            case "meet" or "cutscene" when entry.kind == "story" && (input.Action == "cutscene") == entry.cutscene:
                if (progress.ContainsKey(key)) return null;
                if (entry.cutscene && !WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, entry.location))
                    return GameErrors.PositionNotSynced;
                if (!available || input.Location != entry.location || !entry.WithinHours(input.Time) ||
                    entry.clearWeather && (input.Rain || FarmWeather.IsRain(WeatherForDay(doc.UserId, doc.GameDay))) ||
                    entry.HasTile && (input.X != entry.x || input.Y != entry.y ||
                        !IsNearEventTile(doc.UserId, entry.location, entry.x, entry.y)))
                    return "Chưa đủ điều kiện gặp nhân vật.";
                error = entry.cutscene && doc.Inventory.Any(slot => slot.ItemId == entry.rewardItem)
                    ? null : GrantEventItem(doc, items, entry.rewardItem);
                // Event.command_speak: whoever talks in a scene is met (Willy and his rod).
                if (error == null) Meet(doc, entry.actor);
                // Lewis showed the farmer round the Community Center: people have heard.
                if (error == null && entry.id == "community_center") BeginTopic(doc, "cc_Begin");
                break;
            case "find" when entry.HasLostItem:
                string found = key + "/found";
                if (progress.ContainsKey(found)) return null;
                if (!progress.ContainsKey(key) || doc.Progress.StoryQuests?.Dropped.Contains(entry.id) == true || input.Location != entry.location ||
                    input.X != entry.x || input.Y != entry.y || !IsNearEventTile(doc.UserId, entry.location, entry.x, entry.y))
                    return "Hãy đọc thư trước và tìm ở đúng địa điểm.";
                key = found;
                error = GrantEventItem(doc, items, entry.item);
                break;
            // "critter_forage": a rabbit diving into the bush shakes it (Rabbit -> Bush.performUseAction);
            // the berries fall on the ground by the bush instead of into the bag (CritterShakes.cs).
            case "forage" or "critter_forage" when entry.kind == "forage":
                bool byCritter = input.Action == "critter_forage";
                if (!entry.IsDue(date) ||
                    input.Location is not ("Farm" or "Forest" or "Backwoods" or "Mountain" or "BusStop" or "Railroad" or "Woods") ||
                    input.X is < 0 or > 200 || input.Y is < 0 or > 200 ||
                    !(byCritter ? IsNearCritterTile(doc.UserId, input.Location, input.X, input.Y)
                        : IsNearEventTile(doc.UserId, input.Location, input.X, input.Y)))
                    return "Không có quả để hái ở đây.";
                string today = key + "/" + date.Day + "/";
                key = today + input.Location + "/" + input.X + "/" + input.Y;
                if (progress.ContainsKey(key)) return null;
                if (progress.Keys.Count(value => value.StartsWith(today, StringComparison.Ordinal)) >= 30)
                    return "Bạn đã hái hết phần quả dại hôm nay.";
                // Salmonberry in spring, Blackberry in fall; 1 + Foraging level / 4 berries,
                // iridium quality for the Botanist.
                string berry = entry.id == "blackberry_season" ? "object_410" : "object_296";
                if (doc.Progress.Professions.Contains(16)) berry += "@4";
                int foraging = GameProgression.LevelFromExperience(doc.SkillExperience[2]);
                if (byCritter) { error = null; Drop(doc, input.Location, input.X, input.Y, berry, 1 + foraging / 4); }
                else error = GrantEventItem(doc, items, berry, 1 + foraging / 4);
                break;
            case "deliver" when entry.kind == "mail" && entry.item.Length > 0:
                string read = key;
                key += "/delivered";
                if (progress.ContainsKey(key)) return null;
                if (doc.Progress.StoryQuests?.Dropped.Contains(entry.id) == true) return "Bạn đã hủy nhiệm vụ này.";
                if (!progress.ContainsKey(read) || entry.HasLostItem && !progress.ContainsKey(read + "/found") ||
                    input.Npc != entry.target)
                    return "Nhiệm vụ chưa mở hoặc người nhận không đúng.";
                error = DeliverEventItem(doc, entry, input.Slot);
                // ItemDeliveryQuest: +255 friendship; LostItemQuest: +250.
                if (error == null && db != null)
                {
                    Meet(doc, entry.target);
                    AdjustFriendship(doc, db, entry.target, entry.HasLostItem ? 250 : 255);
                }
                break;
            case "brew" when entry.id == "summer_14_1":
                if (!progress.ContainsKey(key) || progress.ContainsKey(key + "/delivered") ||
                    input.Location != "Saloon")
                    return "Hãy đọc thư của Pam và mang hoa bia tới quán của Gus.";
                var hops = doc.Inventory.Find(stack => stack.Slot == input.Slot && stack.ItemId == "object_304" &&
                    stack.Amount > 0);
                if (hops == null) return "Hãy cầm hoa bia trên tay.";
                if (--hops.Amount == 0) doc.Inventory.Remove(hops);
                return GrantEventItem(doc, items, entry.item);
            case "visit" when entry.kind == "festival":
                // The Night Market replaces the Beach all day; only its stalls wait for 17:00.
                if (!entry.IsDue(date) || entry.activity != "market" && !entry.WithinHours(input.Time) ||
                    input.Location != entry.location)
                    return "Lễ hội chưa mở cửa.";
                key += "/visit/" + date.Day;
                if (progress.ContainsKey(key)) return null;
                error = null;
                break;
            case "activity" when entry.kind == "festival":
                if (progress.ContainsKey(key)) return null;
                if (!entry.IsDue(date) || !progress.ContainsKey(key + "/visit/" + date.Day) ||
                    input.Location != entry.map)
                    return "Hãy vào lễ hội để tham gia.";
                if (entry.activity == "market") key += "/night/" + date.Day;
                if (progress.ContainsKey(key)) return null;
                error = CompleteFestivalActivity(doc, entry, input, items, db);
                break;
            case "submarine" or "submarine_up" when entry.activity == "market":
                // Submarine "SubmergeQuestion_Yes": 1000g a dive; "AscendQuestion_Yes" surfaces it.
                if (!entry.IsDue(date) || !progress.ContainsKey(key + "/visit/" + date.Day) ||
                    input.Location != "Submarine")
                    return "Hãy lên tàu ngầm ở Chợ Đêm.";
                if (input.Action == "submarine_up")
                {
                    SubmarineDives.TryRemove(doc.UserId, out _);
                    return null;
                }
                if (SubmarineDives.TryGetValue(doc.UserId, out int dove) && dove == doc.GameDay)
                    return "Tàu ngầm đang ở dưới đáy biển.";
                if (doc.Money < 1000) return "Bạn không đủ tiền.";
                doc.Spend(1000, MoneyReason.EventPurchase);
                SubmarineDives[doc.UserId] = doc.GameDay;
                return null;
            case "warper" when entry.activity == "market":
                // BeachNightMarket "WarperQuestion": 250g for what a Warp Totem: Farm does, any number of times.
                if (!entry.IsDue(date) || !progress.ContainsKey(key + "/visit/" + date.Day) ||
                    input.Location != entry.map)
                    return "Hãy đến chỗ người dịch chuyển ở Chợ Đêm.";
                if (doc.Money < 250) return "Bạn không đủ tiền.";
                doc.Spend(250, MoneyReason.EventPurchase);
                return null;
            case "coffee" or "painting" or "pearl" when entry.activity == "market":
                if (!entry.IsDue(date) || !progress.ContainsKey(key + "/visit/" + date.Day))
                    return "Chợ Đêm chưa mở cửa.";
                // The gift giver and the painter open at 17:00 (BeachNightMarket.checkAction).
                if (input.Action != "pearl" && input.Time < 1700) return "Quầy này đến 5 giờ chiều mới mở.";
                if (input.Action == "pearl")
                {
                    key = "night_market/pearl";
                    if (progress.ContainsKey(key)) return null;
                    if (input.Location != "MermaidHouse" || input.Slots == null ||
                        !input.Slots.SequenceEqual(new[] { 1, 5, 4, 2, 3 }))
                        return "Chuỗi nốt nhạc chưa đúng.";
                    error = GrantEventItem(doc, items, "object_797");
                    break;
                }
                if (input.Location != entry.map) return "Hãy ghé quầy ở bến Chợ Đêm.";
                key += "/" + input.Action + "/" + date.Day;
                if (progress.ContainsKey(key)) return null;
                bool painting = input.Action == "painting";
                if (painting && doc.Money < 1200) return "Cần 1.200g để mua tranh.";
                int paintingId = 1838 + (date.DayOfYear - entry.day) * 2 + (date.Year - 1) % 3 * 6;
                error = GrantEventItem(doc, items, painting ? "furniture_" + paintingId : "coffee");
                if (painting && error == null) doc.Spend(1200, MoneyReason.EventPurchase);
                break;
            case "soup_taste" when entry.activity == "soup":
                if (!entry.IsDue(date) || !progress.ContainsKey(key + "/visit/" + date.Day) || input.Location != entry.map)
                    return "Hãy đến lễ hội Luau.";
                return TasteLuauSoup(doc, entry, db);
            case "ice_start" when entry.activity == "ice":
                if (!entry.IsDue(date) || !progress.ContainsKey(key + "/visit/" + date.Day) ||
                    progress.ContainsKey(key) || input.Location != entry.map)
                    return "Hãy vào Lễ hội Băng để thi câu cá.";
                return StartIceFishing(doc);
            case "egg_start" or "egg_pick" when entry.activity == "egg":
                if (!entry.IsDue(date) || !progress.ContainsKey(key + "/visit/" + date.Day) ||
                    progress.ContainsKey(key) || input.Location != entry.map)
                    return "Cuộc săn trứng chưa bắt đầu.";
                return input.Action == "egg_start" ? StartEggHunt(doc, entry) : PickFestivalEgg(doc, entry, input.X, input.Y);
            case "strawberry" when entry.activity == "egg":
                if (!entry.IsDue(date) || !progress.ContainsKey(key + "/visit/" + date.Day) ||
                    input.Location != entry.map)
                    return "Hãy đến quầy của Pierre tại Lễ hội Trứng.";
                if (doc.Money < 100) return "Hạt dâu tây có giá 100g.";
                error = GrantEventItem(doc, items, "object_745");
                if (error == null) doc.Spend(100, MoneyReason.EventPurchase);
                return error;
            default:
                return "Hành động sự kiện không hợp lệ.";
        }
        if (error != null) return error;
        progress[key] = date.Day;
        return null;
    }

    private static string? GrantEventItem(StateDocument doc, IItemCatalog items, string id, int quantity = 1)
    {
        if (id.Length == 0) return null;
        if (!items.TryGet(id, out var item)) return "Vật phẩm sự kiện chưa được cấu hình.";
        if (!CanAdd(doc.Inventory, id, quantity, item.MaxStack, doc.BagSize)) return "Túi đồ đã đầy.";
        Add(doc.Inventory, id, quantity, item.MaxStack, doc.BagSize);
        return null;
    }

    private static string? DeliverEventItem(StateDocument doc, DailyEventDefinition entry, int slot)
    {
        // ItemDeliveryQuest and LostItemQuest compare the item index only: any quality is taken.
        bool Wanted(StackEntry stack) => RecipeIngredients.BaseId(stack.ItemId) == entry.item && stack.Amount > 0;
        if (!doc.Inventory.Any(stack => stack.Slot == slot && Wanted(stack)) ||
            doc.Inventory.Where(Wanted).Sum(stack => (long)stack.Amount) < entry.quantity)
            return $"Cần chọn đúng vật phẩm và mang đủ {entry.quantity} món.";
        int remaining = entry.quantity;
        foreach (var stack in doc.Inventory.Where(Wanted)
                     .OrderByDescending(stack => stack.Slot == slot).ToArray())
        {
            int consumed = Math.Min(remaining, stack.Amount);
            stack.Amount -= consumed;
            remaining -= consumed;
            if (stack.Amount == 0) doc.Inventory.Remove(stack);
            if (remaining == 0) break;
        }
        // Quest.questComplete: the promised gold waits in the journal's reward box.
        if (entry.gold > 0) doc.Progress.LetterQuestRewards[entry.id] = entry.gold;
        return null;
    }

    private static string? CompleteFestivalActivity(StateDocument doc, DailyEventDefinition entry,
        DailyEventRequest input, IItemCatalog items, GameDb? db = null)
    {
        switch (entry.activity)
        {
            case "dance":
                if (input.Npc == null || !entry.people.Skip(2).Contains(input.Npc))
                    return "Hãy chọn một ứng viên khiêu vũ.";
                if (doc.Progress.FriendshipPoints.GetValueOrDefault(input.Npc) < 1000) return "Bạn cần đạt 4 tim với người này.";
                // Event.answerDialogue "danceAsk": saying yes is worth a heart.
                if (db != null) AdjustFriendship(doc, db, input.Npc, 250);
                return null;
            case "soup":
                return AddToLuauSoup(doc, entry, input, items);
            case "exchange":
                return ContributeFestivalItem(doc, entry, input, items, db);
            case "grange":
                return JudgeGrangeDisplay(doc, entry, items);
            case "maze":
                if (input.X != entry.spotX || input.Y != entry.spotY ||
                    !IsNearEventTile(doc.UserId, entry.map, entry.spotX, entry.spotY))
                    return "Hãy tìm rương cuối mê cung.";
                return GrantEventItem(doc, items, entry.rewardItem);
            case "egg":
                return AwardEggHunt(doc, entry, items);
            case "ice":
                return FinishIceFishing(doc, entry, input.X, items);
            case "jellies":
            case "market":
                return null;
            default:
                return "Hoạt động lễ hội chưa được cấu hình.";
        }
    }

    private static bool IsNearEventTile(Guid userId, string location, int x, int y) =>
        WorldSessionEndpoints.IsPlayerNearPosition(userId, location, x + 0.5f, 0.5f - y, 2.8f);

    private static string? ContributeFestivalItem(StateDocument doc, DailyEventDefinition entry,
        DailyEventRequest input, IItemCatalog items, GameDb? db = null)
    {
        var stack = doc.Inventory.Find(slot => slot.Slot == input.Slot && slot.Amount > 0);
        if (stack == null || !items.TryGet(stack.ItemId, out var item) || item.IsTool ||
            item.Category == "Weapon" || stack.ItemId is "object_788" or "object_789" or "object_790")
            return "Hãy chọn một vật phẩm phù hợp trong túi.";
        if (entry.activity == "soup" && item.Edibility <= 0) return "Chọn một nguyên liệu ăn được.";
        if (entry.activity == "exchange" && input.Npc != SecretVillagers(doc.UserId, new FarmDate(doc.GameDay)).Recipient)
            return "Đây không phải người bạn bí mật của bạn.";
        // Remove the gift first so its slot can hold the return gift in a full backpack.
        // Change discards this document if granting the return gift fails.
        if (--stack.Amount == 0) doc.Inventory.Remove(stack);
        if (entry.activity != "exchange") return GrantEventItem(doc, items, entry.rewardItem);
        // Event.chooseSecretSantaGift: the recipient takes the gift (NPC.receiveGift with a 5x
        // friendship multiplier), then the secret gift-giver hands the farmer
        // Utility.getGiftFromNPC(giver) in the "secretSanta" scene.
        if (db != null)
        {
            Meet(doc, input.Npc!);
            LogGift(doc, input.Npc!, item);
            AdjustFriendship(doc, db, input.Npc!, NpcGiftTastes.React(input.Npc!, item, doc.GameDay, 5f).Points);
        }
        var (giftId, amount) = SecretSantaGift(doc.UserId, SecretVillagers(doc.UserId, new FarmDate(doc.GameDay)).Giver,
            new FarmDate(doc.GameDay));
        return GrantEventItem(doc, items, giftId, amount);
    }

    /// <summary>
    /// Utility.getGiftFromNPC: Clint, Marnie, Robin, Willy and Evelyn have their own gifts; children
    /// give a mineral or a crystal; any other villager picks from the adult list.
    /// </summary>
    internal static (string ItemId, int Amount) SecretSantaGift(Guid userId, string giver, FarmDate date)
    {
        // Seeded like the original on winter 25 (year + day 25 + season 3), so the gift stays the same all year.
        var random = new Random(userId.GetHashCode() / 2 + date.Year + 25 + 3);
        (int Index, int Amount)[] gifts = giver switch
        {
            "Clint" => [(337, 1), (336, 5), (random.Next(535, 538), 5)],
            "Marnie" => [(176, 12)],
            "Robin" => [(388, 99), (390, 50), (709, 25)],
            "Willy" => [(690, 25), (687, 1), (703, 1)],
            "Evelyn" => [(223, 1)],
            "Jas" or "Vincent" => [(330, 1), (103, 1), (394, 1), (random.Next(535, 538), 1)],
            _ => [(608, 1), (651, 1), (611, 1), (517, 1), (466, 10), (422, 1), (392, 1), (348, 1), (346, 1),
                (341, 1), (221, 1), (64, 1), (60, 1), (70, 1)]
        };
        var (index, amount) = gifts[random.Next(gifts.Length)];
        return (ObjectItemIds.ForIndex(index), amount);
    }

    private static (string Recipient, string Giver) SecretVillagers(Guid userId, FarmDate date)
    {
        Span<byte> seed = stackalloc byte[20];
        userId.TryWriteBytes(seed);
        BinaryPrimitives.WriteInt32LittleEndian(seed[16..], date.Year);
        byte[] hash = SHA256.HashData(seed);
        var villagers = EventCalendar.Value.Villagers;
        int recipient = (int)(BinaryPrimitives.ReadUInt32LittleEndian(hash) % (uint)villagers.Count);
        int offset = 1 + (int)(BinaryPrimitives.ReadUInt32LittleEndian(hash.AsSpan(4)) % (uint)(villagers.Count - 1));
        return (villagers[recipient], villagers[(recipient + offset) % villagers.Count]);
    }

    private static DailyEventStatus DailyEventSnapshot(StateDocument doc)
    {
        var date = new FarmDate(doc.GameDay);
        var progress = doc.Progress.DailyEvents;
        var (recipient, giver) = SecretVillagers(doc.UserId, date);
        bool revealed = date.DayOfYear >= 109 ||
            progress.ContainsKey(EventCalendar.Value.Find("winter_18")!.Key(date));
        bool exchanged = progress.ContainsKey(EventCalendar.Value.Find("winter_star")!.Key(date));
        int fairScore = doc.Progress.FestivalScores.GetValueOrDefault("fair/" + date.Year);
        return new(progress.Select(pair => new DailyEventStamp(pair.Key, pair.Value)).ToArray(),
            revealed ? recipient : "", exchanged ? giver : "", fairScore)
        {
            StarTokens = StarTokens(doc),
            WheelLanded = doc.Progress.FestivalScores.GetValueOrDefault("fair/wheel/" + doc.GameDay),
            SecretGift = exchanged ? SecretSantaGift(doc.UserId, giver, date).ItemId : "",
            GrangeDisplay = doc.Progress.GrangeDisplay?.ToArray() ?? [],
            GrangePrizeWaits = progress.ContainsKey(EventCalendar.Value.Find("fair")!.Key(date)) &&
                !progress.ContainsKey(EventCalendar.Value.Find("fair")!.Key(date) + "/prize"),
            LuauScore = doc.Progress.FestivalScores.TryGetValue(EventCalendar.Value.Find("luau")!.Key(date), out int soup) ? soup : -1,
            SecretGiftAmount = exchanged ? SecretSantaGift(doc.UserId, giver, date).Amount : 0
        };
    }
}

public sealed record DailyEventRequest(Guid RequestId, string? EventId, string? Action, int Day,
    string? Location = null, int Time = 600, bool Rain = false, string? Npc = null, int Slot = -1,
    int X = 0, int Y = 0, int[]? Slots = null);
public sealed record DailyEventStamp(string Key, int Day);
public sealed record DailyEventStatus(DailyEventStamp[] Completed, string SecretRecipient, string SecretGiver,
    int FairScore)
{
    /// <summary>Today's star tokens at the fair.</summary>
    public int StarTokens { get; init; }
    /// <summary>What lies on the farmer's stand at the fair, by place (0-8).</summary>
    public StackEntry[] GrangeDisplay { get; init; } = [];
    /// <summary>The stand has been judged and Lewis still holds the prize.</summary>
    public bool GrangePrizeWaits { get; init; }
    /// <summary>Where the last wheel spin stopped: 1 green, 2 orange, 0 none yet.</summary>
    public int WheelLanded { get; init; }
    /// <summary>What the secret gift-giver handed over this year ("" before the exchange), and how many.</summary>
    public string SecretGift { get; init; } = "";
    /// <summary>This year's Luau soup score (Event.governorTaste 0-6), -1 before anything went in.</summary>
    public int LuauScore { get; init; } = -1;
    public int SecretGiftAmount { get; init; }
}
