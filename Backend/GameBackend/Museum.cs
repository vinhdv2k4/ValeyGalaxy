using System.Globalization;

/// <summary>
/// The museum (LibraryMuseum, "ArchaeologyHouse"): artifacts and minerals are donated one of each
/// kind, 95 in all, each on the table the farmer picks, and Gunther hands out rewards as the
/// collection grows: by the number of donations, by the number of artifacts or minerals, and for
/// particular pieces or sets. Each reward is given once. Every farmer has a museum of their own.
/// </summary>
public static partial class GameStateEndpoints
{
    public const string MuseumLocation = "ArchaeologyHouse";
    public const int MuseumPieces = 95;

    /// <summary>A museum reward: what it takes and what it gives (an item, a recipe or a flag).</summary>
    public sealed record MuseumReward(string Key, Func<MuseumCounts, bool> Earned,
        string? ObjectIndexOrId = null, int Amount = 1, string? Recipe = null, string? Flag = null);

    public sealed record MuseumCounts(HashSet<int> Pieces, int Artifacts, int Minerals)
    {
        public int Total => Artifacts + Minerals;
        public bool Has(params int[] pieces) => pieces.All(Pieces.Contains);
    }

    // LibraryMuseum.getRewardsForPlayer, in its order. ObjectIndexOrId: a number is a Data/Objects index (the
    // catalog's own item for it when there is one, such as seeds_cauliflower for 474), otherwise a catalog id.
    public static readonly MuseumReward[] MuseumRewardTable =
    {
        // The Dwarvish Translation Guide is read when it is taken from the menu.
        new("dwarf", c => c.Has(96, 97, 98, 99), "326", Flag: "canUnderstandDwarves"),
        new("chicken", c => c.Has(113) && c.Artifacts > 4, "furniture_1305"),
        new("arch15", c => c.Artifacts >= 15, "furniture_1304"),
        new("arch20", c => c.Artifacts >= 20, "big_craftable_139"),
        new("burnt_offering", c => c.Has(108, 122) && c.Artifacts > 10, "furniture_1545"),
        new("flute", c => c.Has(119) && c.Artifacts > 2, "464"),
        new("drum", c => c.Has(123) && c.Artifacts > 2, "463"),
        new("ancient_seed", c => c.Has(114), "499"),
        new("ancient_seed_recipe", c => c.Has(114), Recipe: "Ancient Seeds"),
        new("sloth_l", c => c.Has(579, 581, 582), "furniture_1301"),
        new("sloth_2", c => c.Has(583, 584), "furniture_1302"),
        new("sloth_3", c => c.Has(580, 585), "furniture_1303"),
        new("mineral11", c => c.Minerals > 10, "furniture_1298"),
        new("mineral31", c => c.Minerals > 30, "furniture_1299"),
        new("mineral21", c => c.Minerals > 20, "big_craftable_94"),
        new("mineral50", c => c.Minerals >= 50, "74"), // Prismatic Shard in place of the Crystalarium (diamonds stay a leaderboard prize)
        new("mineral40", c => c.Minerals > 40, "furniture_131"),
        // By total donations. 60 pieces give no item: they bring Gunther to the farm with the Rusty Key (RustyKeyVisit).
        new("museum5", c => c.Total >= 5, "474", 9),
        new("museum10", c => c.Total >= 10, "479", 9),
        new("museum15", c => c.Total >= 15, "486"),
        new("museum20", c => c.Total >= 20, "furniture_1541"),
        new("museum25", c => c.Total >= 25, "furniture_1554"),
        new("museum30", c => c.Total >= 30, "furniture_1669"),
        new("museum35", c => c.Total >= 35, "490", 9),
        new("museum40", c => c.Total >= 40, "big_craftable_140"),
        new("museum50", c => c.Total >= 50, "furniture_1671"),
        new("museum70", c => c.Total >= 70, "253", 3),
        new("museum80", c => c.Total >= 80, "688", 5),
        new("museum90", c => c.Total >= 90, "279"),
        new("museumComplete", c => c.Total >= MuseumPieces, "434")
    };

    /// <summary>The event getRewardsForPlayer marks as seen at 60 pieces, and the one it lets happen on the Farm.</summary>
    internal const string SixtyPiecesFlag = "295672", RustyKeyVisit = "66", RustyKeyFlag = "rustyKey";
    private const string ArtifactFoundFlag = "artifactFound", LostBookFlag = "lostBookFound";
    // Data/Quests 23 ("Archaeology": see Gunther) and 24 (donate a piece, 250g).
    private const string FindQuest = "quest23", DonateQuest = "quest24", DonateQuestDone = "quest24Done";
    private const int DonateQuestGold = 250;
    // The counter's tiles ("Gunther" and "Rearrange" on the Buildings layer).
    private const int GuntherX = 3, RearrangeX = 2, CounterY = 9;
    private const float CounterReach = 3f;

    // ArchaeologyHouse's museum tables (Buildings tiles 1072-1074, 1237-1238), rows top to bottom.
    public static readonly (int X, int Y)[] MuseumTables =
    {
        (26, 5), (29, 5), (30, 5), (31, 5), (32, 5), (33, 5), (34, 5), (35, 5), (36, 5), (48, 5),
        (26, 6), (28, 6), (29, 6), (30, 6), (31, 6), (32, 6), (33, 6), (34, 6), (35, 6), (36, 6),
        (37, 6), (39, 6), (40, 6), (41, 6), (42, 6), (43, 6), (44, 6), (45, 6), (46, 6), (48, 6),
        (26, 7), (39, 7), (40, 7), (41, 7), (42, 7), (43, 7), (44, 7), (45, 7), (46, 7), (48, 7),
        (26, 8), (26, 9), (28, 9), (29, 9), (30, 9), (31, 9), (32, 9), (33, 9), (34, 9), (35, 9),
        (36, 9), (26, 10), (28, 10), (29, 10), (30, 10), (31, 10), (32, 10), (33, 10), (34, 10), (35, 10),
        (36, 10), (26, 11), (30, 13), (31, 13), (32, 13), (33, 13), (34, 13), (30, 14), (31, 14), (32, 14),
        (33, 14), (34, 14), (28, 15), (29, 15), (30, 15), (31, 15), (32, 15), (33, 15), (34, 15), (35, 15),
        (36, 15), (42, 15), (43, 15), (44, 15), (45, 15), (46, 15), (47, 15), (28, 16), (29, 16), (30, 16),
        (31, 16), (32, 16), (33, 16), (34, 16), (35, 16), (36, 16), (42, 16), (43, 16), (44, 16), (45, 16),
        (46, 16), (47, 16)
    };

    // Every museum piece in its default order: artifacts, then minerals, each by object index
    // (the client's MuseumPieces lists the same order).
    private static readonly Lazy<int[]> MuseumOrder = new(() =>
    {
        var artifacts = new List<int>();
        var minerals = new List<int>();
        for (int index = 0; index < 1000; index++)
        {
            if (!GameObjectData.TryGet(index, out var info)) continue;
            if (info.IsArtifact) artifacts.Add(index);
            else if (info.Type.StartsWith("Minerals", StringComparison.Ordinal)) minerals.Add(index);
        }
        return artifacts.Concat(minerals).ToArray();
    });

    /// <summary>
    /// Where every donated piece stands (piece -> table index): its saved place, else its default
    /// table (its rank among all pieces) when free, else the first free table.
    /// </summary>
    internal static Dictionary<int, int> MuseumLayout(PlayerProgress progress)
    {
        var layout = new Dictionary<int, int>();
        var taken = new HashSet<int>();
        foreach (int piece in progress.MuseumDonations)
            if (progress.MuseumPlacements.TryGetValue(piece, out int table) && table >= 0 &&
                table < MuseumTables.Length && taken.Add(table))
                layout[piece] = table;
        foreach (int piece in progress.MuseumDonations)
        {
            if (layout.ContainsKey(piece)) continue;
            int rank = Array.IndexOf(MuseumOrder.Value, piece);
            int table = rank >= 0 && rank < MuseumTables.Length && !taken.Contains(rank) ? rank
                : Enumerable.Range(0, MuseumTables.Length).FirstOrDefault(index => !taken.Contains(index), -1);
            if (table < 0) continue;
            layout[piece] = table;
            taken.Add(table);
        }
        return layout;
    }

    public const string LostBookId = "object_102";
    public const int LostBooks = 21;

    /// <summary>
    /// Object 102 "Lost Book" is never kept: wherever it lands (the bag, a chest) it goes straight
    /// to the library, which counts the books found, up to 21.
    /// </summary>
    private static void SendLostBooksToLibrary(StateDocument doc)
    {
        int found = 0;
        foreach (var stack in doc.Inventory.Where(stack => stack.ItemId == LostBookId).ToList())
        {
            found += stack.Amount;
            doc.Inventory.Remove(stack);
        }
        foreach (var chest in doc.Chests)
            foreach (var stack in chest.Slots.Where(stack => stack.ItemId == LostBookId).ToList())
            {
                found += stack.Amount;
                chest.Slots.Remove(stack);
            }
        if (found > 0) FindLostBooks(doc, found);
    }

    /// <summary>
    /// Farmer.foundArtifact(102): a lost book goes straight to the library, up to 21 of them. The first one mails
    /// "lostBookFound" for tomorrow (it counts at once: hasOrWillReceiveMail), and everyone is told.
    /// </summary>
    private static void FindLostBooks(StateDocument doc, int amount)
    {
        int found = Math.Min(amount, LostBooks - doc.Progress.LostBooksFound);
        if (found <= 0) return;
        doc.Progress.LostBooksFound += found;
        doc.Progress.Milestones.MailForTomorrow(LostBookFlag, doc.GameDay);
        doc.Progress.Milestones.Seen.Add(ArtifactFoundFlag);
        WorldAnnouncements.Post($"{FarmerNameOf(doc)} đã tìm thấy một cuốn sách thất lạc.");
    }

    /// <summary>Farmer.archaeologyFound and mineralsFound: museum pieces ever held, stored or donated.</summary>
    private static void RecordMuseumFinds(StateDocument doc, IItemCatalog catalog)
    {
        bool nothingFound = doc.Progress.ArtifactsFound.Count == 0 && doc.Progress.LostBooksFound == 0;
        SendLostBooksToLibrary(doc);
        var held = new Dictionary<int, int>();
        void Note(string itemId, int amount)
        {
            if (!catalog.TryGet(itemId, out var item)) return;
            string? kind = MuseumKind(item);
            if (kind == null) return;
            int piece = GameObjectData.IndexOf(item);
            (kind == "Arch" ? doc.Progress.ArtifactsFound : doc.Progress.MineralsFound).Add(piece);
            held[piece] = held.GetValueOrDefault(piece) + amount;
        }
        foreach (var stack in doc.Inventory) Note(stack.ItemId, stack.Amount);
        if (doc.Progress.HeldItem is { } onCursor) Note(onCursor.ItemId, onCursor.Amount);
        foreach (var chest in doc.Chests)
            foreach (var stack in chest.Slots) Note(stack.ItemId, stack.Amount);
        foreach (int piece in doc.Progress.MuseumDonations) held[piece] = held.GetValueOrDefault(piece) + 1;
        // How often each was found (Farmer.foundArtifact and foundMineral): every one more than were kept before.
        foreach (var (piece, amount) in held)
            if (amount > doc.Progress.PiecesKept.GetValueOrDefault(piece))
                doc.Progress.PiecesFound[piece] = doc.Progress.PiecesFound.GetValueOrDefault(piece) +
                    amount - doc.Progress.PiecesKept.GetValueOrDefault(piece);
        doc.Progress.PiecesKept = held;
        foreach (int piece in doc.Progress.MuseumDonations)
        {
            if (!GameObjectData.TryGet(piece, out var info)) continue;
            if (info.IsArtifact) doc.Progress.ArtifactsFound.Add(piece);
            else doc.Progress.MineralsFound.Add(piece);
        }
        var seen = doc.Progress.Milestones.Seen;
        // Farmer.foundArtifact: the very first find (a book does not count) begins quest 23.
        if (nothingFound && doc.Progress.ArtifactsFound.Count > 0 && doc.Progress.LostBooksFound == 0 && !seen.Contains(DonateQuest))
            doc.Progress.Milestones.MailForTomorrow(FindQuest, doc.GameDay);
        if (doc.Progress.ArtifactsFound.Count > 0 || doc.Progress.MineralsFound.Count > 0) seen.Add(ArtifactFoundFlag);
        // Utility.checkItemFirstInventoryAdd: the first Geode is held up.
        if (doc.Inventory.Any(stack => stack.ItemId == "object_535")) seen.Add("geodeFound");
        // Saves from before these flags.
        if (doc.Progress.LostBooksFound > 0) seen.Add(LostBookFlag);
        if (CountMuseum(doc.Progress).Total >= 60) seen.Add(SixtyPiecesFlag);
        if (seen.Contains(RustyKeyFlag)) seen.Add(RustyKeyVisit);
    }

    /// <summary>
    /// Entering the museum with something to donate ("somethingToDonate"): quest 23 (Location) is done and Gunther asks for donations
    /// (event 0 there, which adds quest 24). Its words are not in the project's data.
    /// </summary>
    private static string? MeetGunther(StateDocument doc, IItemCatalog catalog)
    {
        var milestones = doc.Progress.Milestones;
        if (!milestones.Seen.Contains(ArtifactFoundFlag) || !doc.Inventory.Any(stack => catalog.TryGet(stack.ItemId, out var item) &&
                MuseumKind(item) != null && !doc.Progress.MuseumDonations.Contains(GameObjectData.IndexOf(item))))
            return "Bạn chưa tìm thấy gì cho bảo tàng.";
        if (doc.Progress.MuseumDonations.Count == 0) milestones.MailForTomorrow(DonateQuest, doc.GameDay);
        return null;
    }

    // GameLocation.readNote: "lb_N", the shelf's note N was read.
    private const string ReadNote = "lb_";

    private static string? ReadLibraryNote(StateDocument doc, string id)
    {
        if (!int.TryParse(id.AsSpan(ReadNote.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int note) ||
            note >= LostBooks || note > doc.Progress.LostBooksFound) return "Cuốn sách này vẫn chưa được tìm thấy.";
        doc.Progress.Milestones.Seen.Add(ReadNote + note);
        return null;
    }

    /// <summary>The museum quest in the journal: "find" (23), "donate" (24) or none, and the day it began.</summary>
    private static MuseumQuestStatus? MuseumQuestOf(StateDocument doc)
    {
        var milestones = doc.Progress.Milestones;
        string? open = milestones.Seen.Contains(DonateQuestDone) || doc.Progress.MuseumDonations.Count > 0 ? null
            : milestones.Seen.Contains(DonateQuest) ? DonateQuest : milestones.Seen.Contains(FindQuest) ? FindQuest : null;
        // Done, its gold still in the journal's reward box.
        if (open == null && doc.Progress.LetterQuestRewards.ContainsKey(DonateQuest)) open = DonateQuest;
        if (open != null && doc.Progress.StoryQuests?.Dropped.Contains(open) == true) open = null;
        return open == null ? null : new(open, milestones.MailDays.GetValueOrDefault(open));
    }

    /// <summary>"Arch" (artifact) or "Minerals": what the museum takes; null for anything else.</summary>
    internal static string? MuseumKind(ItemDefinition item)
    {
        int index = GameObjectData.IndexOf(item);
        if (index < 0 || !GameObjectData.TryGet(index, out var info)) return null;
        if (info.IsArtifact) return "Arch";
        return info.Type.StartsWith("Minerals", StringComparison.Ordinal) ? "Minerals" : null;
    }

    internal static MuseumCounts CountMuseum(PlayerProgress progress)
    {
        int artifacts = 0, minerals = 0;
        foreach (int piece in progress.MuseumDonations)
        {
            if (!GameObjectData.TryGet(piece, out var info)) continue;
            if (info.IsArtifact) artifacts++;
            else if (info.Type.StartsWith("Minerals", StringComparison.Ordinal)) minerals++;
        }
        return new MuseumCounts(progress.MuseumDonations.ToHashSet(), artifacts, minerals);
    }

    /// <summary>Rewards earned by the collection and not yet collected from Gunther.</summary>
    internal static IEnumerable<MuseumReward> PendingMuseumRewards(PlayerProgress progress)
    {
        var counts = CountMuseum(progress);
        return MuseumRewardTable.Where(reward => !progress.MuseumRewardsClaimed.Contains(reward.Key) && reward.Earned(counts));
    }

    private static bool TryRewardItem(MuseumReward reward, IItemCatalog catalog, out ItemDefinition item)
    {
        item = null!;
        if (reward.ObjectIndexOrId == null) return false;
        return int.TryParse(reward.ObjectIndexOrId, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            ? catalog.TryGetObject(index, out item)
            : catalog.TryGet(reward.ObjectIndexOrId, out item);
    }

    private static void MapMuseum(WebApplication app)
    {
        // MuseumMenu over isItemSuitableForDonation: one piece of a kind the museum does not hold yet, on the
        // free table the farmer picked (the default one when none is named).
        app.MapPost("/api/game/museum/donate", async (HttpRequest request, MuseumDonateRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!AtCounter(doc, GuntherX)) return "Hãy đến quầy của Gunther để quyên góp.";
                // The menu gives the piece on the cursor (slot -1).
                var stack = input.Slot < 0 ? doc.Progress.HeldItem : doc.Inventory.Find(s => s.Slot == input.Slot);
                if (stack == null || stack.Amount < 1 || stack.ItemId != input.ItemId ||
                    !catalog.TryGet(stack.ItemId, out var item) || MuseumKind(item) == null)
                    return "Bảo tàng chỉ nhận cổ vật và khoáng vật.";
                int piece = GameObjectData.IndexOf(item);
                if (doc.Progress.MuseumDonations.Contains(piece)) return "Bảo tàng đã có món này rồi.";
                var layout = MuseumLayout(doc.Progress);
                int chosen = -1;
                if (input.TileX != null || input.TileY != null)
                {
                    chosen = Array.IndexOf(MuseumTables, (input.TileX ?? -1, input.TileY ?? -1));
                    if (chosen < 0) return "Chỉ đặt được hiện vật lên bàn trưng bày.";
                    if (layout.ContainsValue(chosen)) return "Bàn này đã có hiện vật.";
                }
                stack.Amount--;
                if (stack.Amount == 0 && !doc.Inventory.Remove(stack)) doc.Progress.HeldItem = null;
                // The other pieces keep the places they have now.
                doc.Progress.MuseumDonations.Add(piece);
                foreach (var (placed, table) in layout) doc.Progress.MuseumPlacements[placed] = table;
                if (chosen >= 0) doc.Progress.MuseumPlacements[piece] = chosen;
                else if (MuseumLayout(doc.Progress).TryGetValue(piece, out int place)) doc.Progress.MuseumPlacements[piece] = place;
                // Farmer.completeQuest(24): its gold waits in the journal.
                var milestones = doc.Progress.Milestones;
                if (milestones.Seen.Contains(DonateQuest) && milestones.Seen.Add(DonateQuestDone) &&
                    doc.Progress.StoryQuests?.Dropped.Contains(DonateQuest) != true)
                    doc.Progress.LetterQuestRewards[DonateQuest] = DonateQuestGold;
                int total = CountMuseum(doc.Progress).Total;
                WorldAnnouncements.Post(total switch
                {
                    40 => $"Nông trại của {FarmerNameOf(doc)} đã quyên góp 40 hiện vật cho bảo tàng.",
                    MuseumPieces => $"Nông trại của {FarmerNameOf(doc)} đã hoàn thành bộ sưu tập của bảo tàng!",
                    _ => $"{FarmerNameOf(doc)} đã quyên góp {item.Name} cho bảo tàng."
                });
                return null;
            }));

        // MuseumMenu over highlightNoItems ("Rearrange"): a donated piece moves to a free table.
        app.MapPost("/api/game/museum/arrange", async (HttpRequest request, MuseumArrangeRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                // The donation menu moves pieces too.
                if (!AtCounter(doc, RearrangeX) && !AtCounter(doc, GuntherX)) return "Hãy đến quầy của bảo tàng để sắp xếp hiện vật.";
                int target = Array.IndexOf(MuseumTables, (input.TileX, input.TileY));
                if (target < 0) return "Chỉ đặt được hiện vật lên bàn trưng bày.";
                var layout = MuseumLayout(doc.Progress);
                if (!layout.TryGetValue(input.Piece, out int from)) return "Bảo tàng không có hiện vật này.";
                if (from == target) return null;
                if (layout.ContainsValue(target)) return "Bàn này đã có hiện vật.";
                layout[input.Piece] = target;
                doc.Progress.MuseumPlacements.Clear();
                foreach (var (placed, table) in layout) doc.Progress.MuseumPlacements[placed] = table;
                return null;
            }));

        // Gunther's ItemGrabMenu (collectedReward): one reward at a time; with a full bag it stays on the cursor.
        app.MapPost("/api/game/museum/rewards", async (HttpRequest request, MuseumClaimRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!AtCounter(doc, GuntherX)) return "Hãy gặp Gunther ở quầy bảo tàng để nhận thưởng.";
                var reward = PendingMuseumRewards(doc.Progress).FirstOrDefault(entry => entry.Key == input.Key);
                if (reward == null) return "Không có phần thưởng này để nhận.";
                if (reward.Flag != null) doc.Progress.Milestones.Seen.Add(reward.Flag);
                else if (reward.Recipe != null) doc.Progress.LearnedShopRecipes.Add(reward.Recipe);
                else if (!TryRewardItem(reward, catalog, out var item)) return "Phần thưởng này chưa được cấu hình.";
                // The Stardrop is eaten as the menu closes.
                else if (item.Id == StardropId && doc.Progress.StardropsEaten < MaxStardropsEaten) doc.Progress.StardropsEaten++;
                else if (CanAdd(doc.Inventory, item.Id, reward.Amount, item.MaxStack, doc.BagSize))
                    Add(doc.Inventory, item.Id, reward.Amount, item.MaxStack, doc.BagSize);
                else if (doc.Progress.HeldItem == null)
                    doc.Progress.HeldItem = new StackEntry { Slot = -1, ItemId = item.Id, Amount = reward.Amount };
                else return "Túi đồ đã đầy.";
                doc.Progress.MuseumRewardsClaimed.Add(reward.Key);
                return null;
            }));
    }

    private static bool AtCounter(StateDocument doc, int x) =>
        WorldSessionEndpoints.IsPlayerNear(doc.UserId, MuseumLocation, x, CounterY, CounterReach);

    /// <summary>What Gunther's reward menu shows, in order.</summary>
    private static MuseumRewardStatus[] MuseumRewardStatuses(PlayerProgress progress, IItemCatalog catalog) =>
        PendingMuseumRewards(progress).Select(reward => new MuseumRewardStatus(reward.Key,
            TryRewardItem(reward, catalog, out var item) ? item.Id : null, reward.Amount, reward.Recipe, reward.Flag)).ToArray();
}

public record MuseumDonateRequest(Guid RequestId, int Slot, string? ItemId, int? TileX = null, int? TileY = null);
public record MuseumClaimRequest(Guid RequestId, string? Key = null);
public record MuseumArrangeRequest(Guid RequestId, int Piece, int TileX, int TileY);
/// <summary>A donated piece and the museum table it stands on (map tile).</summary>
public record MuseumPlacement(int Piece, int X, int Y);
/// <summary>A museum reward waiting at Gunther's: an item (and how many), a recipe or a flag.</summary>
public record MuseumRewardStatus(string Key, string? ItemId, int Amount, string? Recipe, string? Flag);
public record MuseumQuestStatus(string Quest, int Day);
