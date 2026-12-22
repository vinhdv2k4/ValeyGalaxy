using System.Text.Json;

/// <summary>
/// The secret notes (Data/SecretNotes 1-25; 26 and 27 are later versions' and those from 1001 the island's): with the
/// Magnifying Glass they turn up while killing, fishing, digging, breaking and chopping
/// (GameLocation.tryToCreateUnseenSecretNote), reading one uses it up (Object.performUseAction), and what some of them
/// point to answers only once the note was read. A note is "object_79#N" in the bag.
/// </summary>
public static partial class GameStateEndpoints
{
    public const int SecretNoteCount = 25;
    internal const string SecretNoteId = "object_79", BearEvent = "2120303", QiCaveFlag = "qiCave";
    private const string NecklaceId = "object_191", NecklaceMail = "carolinesNecklace", CharmFlag = "SecretNote20_done",
        GoldLewisFlag = "SecretNote19_done", BushFlag = "secretNote21_done", PlushFlag = "junimoPlush", StoneJunimoFlag = "stoneJunimo";
    private const int SkullSpiritNote = 10, BearNote = 23, NecklaceNote = 25, RabbitsFoot = 446, MapleSyrup = 724;

    private static readonly Lazy<Dictionary<int, string>> SecretNoteTexts = new(() =>
        JsonSerializer.Deserialize<Dictionary<int, string>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "SecretNotes.json")))!);

    /// <summary>checkForBuriedItem of Railroad, Town and Desert: the note, the tile and the object lying there, once.</summary>
    private static readonly (int Note, string Location, int X, int Y, string Item)[] BuriedTreasures =
        [(16, "Railroad", 12, 38, "object_166"), (17, "Town", 98, 4, "object_126"), (18, "Desert", 40, 55, "object_127")];

    private static void MapSecretNotes(WebApplication app)
    {
        app.MapPost("/api/game/notes/read", async (HttpRequest request, SecretNoteRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ReadSecretNote(doc, input.Slot)));
        app.MapPost("/api/game/notes/secret", async (HttpRequest request, SecretNoteRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc => FindNoteSecret(doc, input, catalog)));
        app.MapPost("/api/game/notes/necklace", async (HttpRequest request, QuestTurnInRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => ReturnNecklace(doc, db, input.Npc)));
    }

    /// <summary>
    /// tryToCreateUnseenSecretNote: 80% while none was read, down to 12% for the last; one of those neither read nor
    /// in the bag. 0: none.
    /// </summary>
    public static int NextSecretNote(IReadOnlyCollection<int> seen, IReadOnlyCollection<int> carried, bool qiChallengeDone, Random random)
    {
        if (seen.Count >= SecretNoteCount) return 0;
        double chance = 0.12 + (0.8 - 0.12) * (SecretNoteCount - 1 - seen.Count) / (SecretNoteCount - 1);
        if (random.NextDouble() >= chance) return 0;
        int[] unseen = Enumerable.Range(1, SecretNoteCount)
            .Where(note => !seen.Contains(note) && !carried.Contains(note) && (note != SkullSpiritNote || qiChallengeDone)).ToArray();
        return unseen.Length == 0 ? 0 : unseen[random.Next(unseen.Length)];
    }

    /// <summary>The note's number, or 0 for any other thing.</summary>
    private static int SecretNoteOf(string itemId) =>
        itemId.StartsWith(SecretNoteId + "#", StringComparison.Ordinal) && int.TryParse(itemId.AsSpan(SecretNoteId.Length + 1), out int note) &&
        note is > 0 and <= SecretNoteCount ? note : 0;

    /// <summary>A note found with <paramref name="chance"/> by a farmer with the Magnifying Glass, as its bag id.</summary>
    private static string? FindSecretNote(StateDocument doc, double chance)
    {
        if (!doc.Progress.DailyEvents.ContainsKey("magnifying_glass") || Random.Shared.NextDouble() >= chance) return null;
        int note = NextSecretNote(doc.Progress.SecretNotesSeen, doc.Inventory.Select(stack => SecretNoteOf(stack.ItemId)).ToHashSet(),
            doc.Progress.StoryQuests?.LettersRead.Contains(QiChallengeLetter) == true, Random.Shared);
        return note == 0 ? null : SecretNoteId + "#" + note;
    }

    private static void DropSecretNote(StateDocument doc, string location, int x, int y, double chance)
    {
        if (FindSecretNote(doc, chance) is string note) Drop(doc, location, x, y, note, 1);
    }

    /// <summary>
    /// A thing cleared outdoors: Object.cutWeed 0.9%, GameLocation.breakStone 0.75%, ResourceClump 5%, and Tree.performToolAction
    /// 0.5% for each blow on the standing trunk, of which only the fall is known here (ten health and the axe's damage give the blows).
    /// </summary>
    private static void DropNoteFromClearing(StateDocument doc, NaturalResourceRequest input, int stage)
    {
        double chance = input.Kind switch
        {
            "weed" => 0.009,
            "stone" => 0.0075,
            "stump" or "log" or "boulder" or "meteorite" => 0.05,
            "tree" when stage >= 5 => 1 - Math.Pow(0.995, 10 - 2 * Math.Clamp(ToolTier(doc, "axe", "Axe"), 0, 4)),
            _ => 0
        };
        DropSecretNote(doc, input.Location!, input.TileX, input.TileY, chance);
    }

    /// <summary>Object.performUseAction for a Secret Note: it is used up, its tastes are known and its quest begins.</summary>
    private static string? ReadSecretNote(StateDocument doc, int slot)
    {
        var held = doc.Inventory.Find(stack => stack.Slot == slot && stack.Amount > 0);
        int note = held == null ? 0 : SecretNoteOf(held.ItemId);
        if (note == 0) return "Ô này không có mảnh ghi chú nào.";
        if (--held!.Amount == 0) doc.Inventory.Remove(held);
        // Utility.ParseGiftReveals.
        foreach (string reveal in SecretNoteTexts.Value[note].Split("%revealtaste:").Skip(1))
        {
            string[] parts = reveal.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[1], out int index)) KnowTaste(doc.Progress, parts[0], index);
        }
        if (!doc.Progress.SecretNotesSeen.Add(note)) return null;
        var seen = doc.Progress.Milestones.Seen;
        if (note == BearNote && !seen.Contains(BearEvent)) StoryQuests.Begin(doc.Progress, StoryQuests.StrangeNote, doc.GameDay);
        if (note == SkullSpiritNote && !seen.Contains(QiCaveFlag)) StoryQuests.Begin(doc.Progress, StoryQuests.CrypticNote, doc.GameDay);
        return null;
    }

    /// <summary>checkForBuriedItem: what a note says lies under this tile, null when nothing (more) does.</summary>
    private static string? BuriedTreasure(StateDocument doc, string location, int x, int y)
    {
        var treasure = Array.Find(BuriedTreasures, spot => spot.Location == location && spot.X == x && spot.Y == y);
        return treasure.Item != null && doc.Progress.SecretNotesSeen.Contains(treasure.Note) &&
            doc.Progress.Milestones.Seen.Add($"SecretNote{treasure.Note}_done") ? treasure.Item : null;
    }

    /// <summary>
    /// Town.checkAction and Bush.shake: the Solid Gold Lewis behind his house (19), the Special Charm for a Rabbit's Foot in the
    /// Joja truck (20), the Junimo Plush in the playground's bush at noon on the 28th (13) and the bush by the river at 0:40 (21).
    /// </summary>
    private static string? FindNoteSecret(StateDocument doc, SecretNoteRequest input, IItemCatalog catalog)
    {
        var seen = doc.Progress.Milestones.Seen;
        var notes = doc.Progress.SecretNotesSeen;
        const string nothing = "Không có gì ở đây cả.";
        bool Near(int x, int y) => WorldSessionEndpoints.IsPlayerNear(doc.UserId, "Town", x, y, 3f);
        // Bush.shake compares timeOfDay itself: only during those ten minutes.
        bool At(int minute) => input.Minute >= minute && input.Minute < minute + 10;
        switch (input.Secret)
        {
            case "lewis" when notes.Contains(19) && Near(57, 81):
                if (seen.Contains(GoldLewisFlag)) return null;
                if (GrantEventItem(doc, catalog, "big_craftable_164") is string full) return full;
                seen.Add(GoldLewisFlag);
                return null;
            case "charm" when notes.Contains(20) && Near(105, 51):
                if (seen.Contains(CharmFlag)) return null;
                var foot = doc.Inventory.Where(stack => ShippingRules.IndexOf(stack.ItemId) == RabbitsFoot && stack.Amount > 0).MinBy(stack => stack.Slot);
                if (foot == null) return "Bạn không có chân thỏ nào.";
                if (--foot.Amount == 0) doc.Inventory.Remove(foot);
                seen.Add(CharmFlag);
                return null;
            case "plush" when new DailyEvents.FarmDate(doc.GameDay).DayOfSeason == 28 && At(720) && Near(20, 8):
                if (seen.Contains(PlushFlag)) return null;
                if (GrantEventItem(doc, catalog, "furniture_1733") is string error) return error;
                seen.Add(PlushFlag);
                return null;
            case "bush" when notes.Contains(21) && At(1480) && Near(47, 100):
                seen.Add(BushFlag);
                return null;
            default:
                return nothing;
        }
    }

    /// <summary>
    /// Town.DayUpdate: the Stone Junimo behind the community center (note 14) stands there from every Spring 2 on, unless the
    /// farmer is a Joja member or something is in its place. An older save gets it at once (Game1.cs:1803).
    /// </summary>
    private static void PlaceStoneJunimo(StateDocument doc)
    {
        doc.Progress.Milestones.Seen.Add(StoneJunimoFlag);
        if (IsJojaMember(doc) || doc.Progress.PlacedObjects.Any(item => item.Location == "Town" && item.X == 57 && item.Y == 16)) return;
        doc.Progress.PlacedObjects.Add(new PlacedObject(doc.UserId, "big_craftable_55", "Town", 57, 16));
    }

    private static void AdoptStoneJunimo(StateDocument doc)
    {
        if (doc.GameDay > 2 && !doc.Progress.Milestones.Seen.Contains(StoneJunimoFlag)) PlaceStoneJunimo(doc);
    }

    /// <summary>Railroad.getFish: with note 25 read, the first catch is Caroline's necklace, once.</summary>
    private static bool NecklaceWaits(StateDocument doc) =>
        doc.Progress.SecretNotesSeen.Contains(NecklaceNote) && !doc.Progress.Milestones.Seen.Contains(NecklaceMail);

    private static void FindNecklace(StateDocument doc)
    {
        doc.Progress.Milestones.MailForTomorrow(NecklaceMail, doc.GameDay);
        StoryQuests.Begin(doc.Progress, StoryQuests.NecklaceForAbigail, doc.GameDay);
        StoryQuests.Begin(doc.Progress, StoryQuests.NecklaceForCaroline, doc.GameDay);
    }

    /// <summary>
    /// SecretLostItemQuest.checkIfComplete (128 and 129): the one of the two spoken to takes the necklace out of the bag;
    /// the other's quest goes.
    /// </summary>
    private static string? ReturnNecklace(StateDocument doc, GameDb db, string? npc)
    {
        const string nothing = "Người này không cần món đó.";
        if (npc is not ("Abigail" or "Caroline")) return nothing;
        if (NpcWhereabouts.AbsenceReason(doc.UserId, doc.GameDay, npc) is string away) return away;
        bool abigail = npc == "Abigail";
        var necklace = doc.Inventory.Find(stack => stack.ItemId == NecklaceId && stack.Amount > 0);
        if (necklace == null || !StoryQuests.Complete(doc.Progress, abigail ? StoryQuests.NecklaceForAbigail : StoryQuests.NecklaceForCaroline, doc.GameDay))
            return nothing;
        StoryQuests.Remove(doc.Progress, abigail ? StoryQuests.NecklaceForCaroline : StoryQuests.NecklaceForAbigail);
        if (--necklace.Amount == 0) doc.Inventory.Remove(necklace);
        AdjustFriendship(doc, db, npc, abigail ? 100 : 50);
        return null;
    }

    /// <summary>Farmer.DailyLuck: the day's luck and the Special Charm's 0.025.</summary>
    private static double LuckOf(StateDocument doc, int? day = null) =>
        Math.Clamp(DailyLuck.For(doc.UserId, day ?? doc.GameDay) + (doc.Progress.Milestones.Seen.Contains(CharmFlag) ? 0.025 : 0), -0.2, 0.2);
}

public sealed record SecretNoteRequest(Guid RequestId, int Slot = -1, string? Secret = null, int Minute = 0);
