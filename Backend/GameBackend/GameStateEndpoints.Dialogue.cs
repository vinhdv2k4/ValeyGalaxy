using System.Collections.Concurrent;
using System.Text.Json;
using NpcDialogues;

/// <summary>
/// What the villagers' lines do (Dialogue.cs): the "$1" lines and news said only once, a present in a "[184]",
/// and the answers of a "$q", whose friendship is read from the line itself and counts once.
/// </summary>
public static partial class GameStateEndpoints
{
    // Event.command_addConversationTopic without a number of days.
    private const int DefaultTopicDays = 4;

    // WorldChangeEvent: the repairs the villagers talk about, from the morning after the room was restored.
    private static readonly (string Room, string Topic, int Days)[] RepairTopics =
    {
        ("pantry", "cc_Greenhouse", 3), ("vault", "cc_Bus", 7), ("boiler", "cc_Minecart", 7),
        ("crafts", "cc_Bridge", 7), ("fish", "cc_Boulder", 7)
    };

    private static void MapNpcDialogue(WebApplication app)
    {
        // The farmer has read a line that only comes once, or one with a present in it.
        app.MapPost("/api/game/npc/line", async (HttpRequest request, NpcLineRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => HearLine(doc, db, catalog, input.Npc, input.Key)));

        app.MapPost("/api/game/npc/answer", async (HttpRequest request, NpcAnswerRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => AnswerVillager(doc, db, input)));
    }

    /// <summary>The line a villager can have said here and now, or why not.</summary>
    private static string? LineSaid(StateDocument doc, GameDb db, string? npc, string? key, out string raw)
    {
        raw = "";
        if (string.IsNullOrWhiteSpace(npc) || !NpcGiftTastes.IsKnownNpc(npc) || NpcLines.Of(npc) is not { } lines)
            return "Nhân vật không hợp lệ.";
        if (NpcWhereabouts.AbsenceReason(doc.UserId, doc.GameDay, npc) is string away) return away;
        string? map = WorldSessionEndpoints.LocationOf(doc.UserId) is string location ? NpcWhereabouts.MapOf(location) : null;
        // The line of the day was chosen in the morning: today's friendship may be a heart more or less.
        int hearts = HasMet(doc, db, npc) ? FriendshipRow(doc, db, npc).Points / 250 + 1 : 0;
        if (!DialogueKeys.CanBeSaid(npc, lines, DialogueFactsFor(doc), map, hearts, key)) return $"{npc} không nói câu này.";
        raw = lines[key!];
        return null;
    }

    private static string? HearLine(StateDocument doc, GameDb db, IItemCatalog catalog, string? npc, string? key)
    {
        if (LineSaid(doc, db, npc, key, out string raw) is string refused) return refused;
        var heard = doc.Progress.DialogueHeard;
        // NPC.checkForNewCurrentDialogue: "dumped" news is the only kind repeated.
        if (ActiveTopics(doc).Contains(key!) && !key!.Contains("dumped", StringComparison.Ordinal)) heard.Add(npc + "_" + key);
        if (DialogueKeys.OnceIdIn(raw) is string once) heard.Add(once);
        // Farmer.revealGiftTaste: known from now on, without a gift given.
        foreach (var (who, index) in DialogueKeys.RevealsIn(raw))
            if (NpcGiftTastes.IsKnownNpc(who)) KnowTaste(doc.Progress, who, index);
        int[] items = DialogueKeys.ItemsIn(raw);
        if (items.Length == 0 || !FirstToday(doc, npc + "/" + key + "/item")) return null;
        string id = ObjectItemIds.ForIndex(items[Random.Shared.Next(items.Length)]);
        // Farmer.addItemToInventoryBool: with a full bag the present is lost.
        if (!catalog.TryGet(id, out var item) || !CanAdd(doc.Inventory, id, 1, item.MaxStack, doc.BagSize)) return null;
        Add(doc.Inventory, id, 1, item.MaxStack, doc.BagSize);
        doc.DialogueGift = id;
        return null;
    }

    /// <summary>Dialogue.chooseResponse: Farmer.changeFriendship and addSeenResponse.</summary>
    private static string? AnswerVillager(StateDocument doc, GameDb db, NpcAnswerRequest input)
    {
        if (LineSaid(doc, db, input.Npc, input.Key, out string raw) is string refused) return refused;
        var responses = DialogueKeys.ResponsesIn(raw);
        if (input.Choice < 0 || input.Choice >= responses.Count) return "Câu trả lời không hợp lệ.";
        // Two answers with the same reply are the same answer: the first of them counts.
        var response = responses.Find(other => other.Key == responses[input.Choice].Key)!;
        var answers = doc.Progress.DialogueAnswers;
        // Asked only while none of the ids of "$q 19/20" is answered; an answer of id -1 is not remembered, so
        // its question, and its friendship, come back on another day.
        bool asked = !DialogueKeys.QuestionIdsIn(raw).Any(answers.Contains);
        if (!asked || !FirstToday(doc, input.Npc + "/" + input.Key + "/answer")) return null;
        if (response.Id != -1) answers.Add(response.Id);
        AdjustFriendship(doc, db, input.Npc!, response.Friendship);
        return null;
    }

    private static bool FirstToday(StateDocument doc, string mark)
    {
        var days = doc.Progress.DialogueDays;
        foreach (string old in days.Where(pair => pair.Value != doc.GameDay).Select(pair => pair.Key).ToArray()) days.Remove(old);
        return days.TryAdd(mark, doc.GameDay);
    }

    /// <summary>Farmer.activeDialogueEvents.Add from an event: the villagers talk about it from now on.</summary>
    private static void BeginTopic(StateDocument doc, string topic) => doc.Progress.DialogueTopics.TryAdd(topic, doc.GameDay);

    /// <summary>
    /// Farmer.activeDialogueEvents today, oldest first. The number of days goes down every night and the topic
    /// goes when it falls below 0, so one that begins with 7 is still news a week later.
    /// </summary>
    private static string[] ActiveTopics(StateDocument doc)
    {
        // Farmer(): "Introduction" begins with 6, and the night before the first morning already took one.
        var topics = new List<(string Name, int From, int Last)> { ("Introduction", 0, 6) };
        // The night's scene begins it: only the first of the rooms finished on a day has one, and Joja's greenhouse none.
        var nights = new HashSet<int>();
        foreach (var (room, topic, days) in RepairTopics)
            if (doc.Progress.Milestones.Rooms.Contains(room) && doc.Progress.Milestones.RoomDays.TryGetValue(room, out int day) &&
                nights.Add(day) && !(room == "pantry" && doc.Progress.Milestones.Seen.Contains("joja_pantry")))
                topics.Add((topic, day + 1, day + 1 + days));
        foreach (var (topic, day) in doc.Progress.DialogueTopics)
            // JojaMart.viewJojaNote: "joja_Begin" lasts 7 days, WorldChangeEvent's "movieTheater" 3, the others are from events.
            topics.Add((topic, day, day + (topic switch { "joja_Begin" => 7, "movieTheater" => 3, _ => DefaultTopicDays })));
        return topics.Where(topic => topic.From <= doc.GameDay && doc.GameDay <= topic.Last)
            .OrderBy(topic => topic.From).Select(topic => topic.Name).ToArray();
    }

    private static DialogueFacts DialogueFactsFor(StateDocument doc) => new()
    {
        AbsoluteDay = doc.GameDay,
        Raining = DailyEvents.FarmWeather.IsRain(WeatherForDay(doc.UserId, doc.GameDay)),
        CommunityCenterOpen = doc.Progress.Milestones.Seen.Contains("community_opening"),
        Topics = ActiveTopics(doc),
        Answered = doc.Progress.DialogueAnswers.Contains,
        Mail = flag => doc.Progress.DialogueHeard.Contains(flag) || doc.Progress.Milestones.Seen.Contains(flag)
    };

    private static DialogueStatus DialogueStatusFor(StateDocument doc) => new(
        doc.Progress.DialogueAnswers.Order().ToArray(),
        doc.Progress.DialogueHeard.Order(StringComparer.Ordinal).ToArray(),
        ActiveTopics(doc), doc.DialogueGift ?? "");
}

/// <summary>Characters/Dialogue, the same files the game speaks from.</summary>
internal static class NpcLines
{
    private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>?> Files = new(StringComparer.Ordinal);

    internal static IReadOnlyDictionary<string, string>? Of(string npc) => Files.GetOrAdd(npc, static name =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "Dialogue", name + ".json");
        return NpcGiftTastes.IsKnownNpc(name) && File.Exists(path)
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) : null;
    });
}

/// <summary>What the client needs to choose the lines: answers given, "$1" ids and news heard, news going round.</summary>
public sealed record DialogueStatus(int[] Answers, string[] Heard, string[] Topics, string Gift);

public sealed record NpcLineRequest(Guid RequestId, string? Npc, string? Key);
public sealed record NpcAnswerRequest(Guid RequestId, string? Npc, string? Key, int Choice = -1);
