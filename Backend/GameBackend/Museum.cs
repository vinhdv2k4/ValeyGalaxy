using System.Globalization;

/// <summary>
/// The museum (LibraryMuseum, "ArchaeologyHouse"): artifacts and minerals are donated one of each
/// kind, 95 in all, and Gunther hands out rewards as the collection grows: by the number of
/// donations, by the number of artifacts or minerals, and for particular pieces or sets.
/// Each reward is given once (its key is the Data/MuseumRewards entry it stands for).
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

    // Data/MuseumRewards. ObjectIndexOrId: a number is a Data/Objects index (the catalog's own item
    // for it when there is one, such as seeds_cauliflower for 474), otherwise a catalog id.
    public static readonly MuseumReward[] MuseumRewardTable =
    {
        // Sets and particular pieces.
        new("dwarf", c => c.Has(96, 97, 98, 99), Flag: "canUnderstandDwarves"),
        new("chicken", c => c.Has(113) && c.Artifacts > 4, "furniture_1305"),
        new("burnt_offering", c => c.Has(108, 122) && c.Artifacts > 10, "furniture_1545"),
        new("flute", c => c.Has(119) && c.Artifacts > 2, "464"),
        new("drum", c => c.Has(123) && c.Artifacts > 2, "463"),
        new("ancient_seed", c => c.Has(114), "499"),
        new("ancient_seed_recipe", c => c.Has(114), Recipe: "Ancient Seeds"),
        new("sloth_l", c => c.Has(579, 581, 582), "furniture_1301"),
        new("sloth_2", c => c.Has(583, 584), "furniture_1302"),
        new("sloth_3", c => c.Has(580, 585), "furniture_1303"),
        // By artifacts.
        new("arch15", c => c.Artifacts >= 15, "furniture_1304"),
        new("arch20", c => c.Artifacts >= 20, "big_craftable_139"),
        // By minerals.
        new("mineral11", c => c.Minerals > 10, "furniture_1298"),
        new("mineral21", c => c.Minerals > 20, "big_craftable_94"),
        new("mineral31", c => c.Minerals > 30, "furniture_1299"),
        new("mineral40", c => c.Minerals > 40, "furniture_131"),
        new("mineral50", c => c.Minerals >= 50, "74"), // Prismatic Shard in place of the Crystalarium (diamonds stay a leaderboard prize)
        // By total donations.
        new("museum5", c => c.Total >= 5, "474", 9),
        new("museum10", c => c.Total >= 10, "479", 9),
        new("museum15", c => c.Total >= 15, "486"),
        new("museum20", c => c.Total >= 20, "furniture_1541"),
        new("museum25", c => c.Total >= 25, "furniture_1554"),
        new("museum30", c => c.Total >= 30, "furniture_1669"),
        new("museum35", c => c.Total >= 35, "490", 9),
        new("museum40", c => c.Total >= 40, "big_craftable_140"),
        new("museum50", c => c.Total >= 50, "furniture_1671"),
        // 60 pieces: Gunther finds the Rusty Key to the sewers.
        new("museum60", c => c.Total >= 60, Flag: "rustyKey"),
        new("museum70", c => c.Total >= 70, "253", 3),
        new("museum80", c => c.Total >= 80, "688", 5),
        new("museum90", c => c.Total >= 90, "279"),
        new("museumComplete", c => c.Total >= MuseumPieces, "434")
    };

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
        if (found > 0) doc.Progress.LostBooksFound = Math.Min(LostBooks, doc.Progress.LostBooksFound + found);
    }

    /// <summary>Farmer.archaeologyFound and mineralsFound: museum pieces ever held, stored or donated.</summary>
    private static void RecordMuseumFinds(StateDocument doc, IItemCatalog catalog)
    {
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
    }

    /// <summary>"Arch" (artifact) or "Minerals": what the museum takes; null for anything else.</summary>
    internal static string? MuseumKind(ItemDefinition item)
    {
        int index = GameObjectData.IndexOf(item);
        if (index < 0 || !GameObjectData.TryGet(index, out var info)) return null;
        if (info.IsArtifact) return "Arch";
        return info.Type.StartsWith("Minerals", StringComparison.Ordinal) ? "Minerals" : null;
    }

    private static MuseumCounts CountMuseum(PlayerProgress progress)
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
        // LibraryMuseum's donation menu: one piece of a kind the museum does not hold yet.
        app.MapPost("/api/game/museum/donate", async (HttpRequest request, MuseumDonateRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, MuseumLocation))
                    return "Hãy vào bảo tàng để quyên góp.";
                var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
                if (stack == null || stack.Amount < 1 || stack.ItemId != input.ItemId ||
                    !catalog.TryGet(stack.ItemId, out var item) || MuseumKind(item) == null)
                    return "Bảo tàng chỉ nhận cổ vật và khoáng vật.";
                int piece = GameObjectData.IndexOf(item);
                if (doc.Progress.MuseumDonations.Contains(piece)) return "Bảo tàng đã có món này rồi.";
                stack.Amount--;
                if (stack.Amount == 0) doc.Inventory.Remove(stack);
                // The new piece takes its place among the others as they stand now.
                var layout = MuseumLayout(doc.Progress);
                doc.Progress.MuseumDonations.Add(piece);
                foreach (var (placed, table) in layout) doc.Progress.MuseumPlacements[placed] = table;
                if (MuseumLayout(doc.Progress).TryGetValue(piece, out int place)) doc.Progress.MuseumPlacements[piece] = place;
                return null;
            }));

        // LibraryMuseum "Rearrange": a donated piece moves to another table; a piece already there
        // takes its old place.
        app.MapPost("/api/game/museum/arrange", async (HttpRequest request, MuseumArrangeRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, MuseumLocation))
                    return "Hãy vào bảo tàng để sắp xếp hiện vật.";
                int target = Array.IndexOf(MuseumTables, (input.TileX, input.TileY));
                if (target < 0) return "Chỉ đặt được hiện vật lên bàn trưng bày.";
                var layout = MuseumLayout(doc.Progress);
                if (!layout.TryGetValue(input.Piece, out int from)) return "Bảo tàng không có hiện vật này.";
                if (from == target) return null;
                int other = -1;
                foreach (var (placed, table) in layout)
                    if (table == target) other = placed;
                layout[input.Piece] = target;
                if (other >= 0) layout[other] = from;
                doc.Progress.MuseumPlacements.Clear();
                foreach (var (placed, table) in layout) doc.Progress.MuseumPlacements[placed] = table;
                return null;
            }));

        // Gunther's reward menu: every earned reward at once; items that do not fit stay for later.
        app.MapPost("/api/game/museum/rewards", async (HttpRequest request, MuseumClaimRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, MuseumLocation))
                    return "Hãy gặp Gunther trong bảo tàng để nhận thưởng.";
                var pending = PendingMuseumRewards(doc.Progress).ToList();
                if (pending.Count == 0) return "Chưa có phần thưởng nào để nhận.";
                var received = new List<MuseumClaimed>();
                foreach (var reward in pending)
                {
                    string? itemId = null;
                    if (reward.Flag != null) doc.Progress.Milestones.Seen.Add(reward.Flag);
                    else if (reward.Recipe != null) doc.Progress.LearnedShopRecipes.Add(reward.Recipe);
                    else if (TryRewardItem(reward, catalog, out var item))
                    {
                        if (!CanAdd(doc.Inventory, item.Id, reward.Amount, item.MaxStack, doc.BagSize)) continue;
                        Add(doc.Inventory, item.Id, reward.Amount, item.MaxStack, doc.BagSize);
                        itemId = item.Id;
                    }
                    else continue;
                    doc.Progress.MuseumRewardsClaimed.Add(reward.Key);
                    received.Add(new MuseumClaimed(reward.Key, itemId, itemId == null ? 0 : reward.Amount,
                        reward.Recipe, reward.Flag));
                }
                if (received.Count == 0) return "Túi đồ đầy, hãy dọn chỗ để nhận thưởng.";
                doc.MuseumClaim = received.ToArray();
                return null;
            }));
    }
}

public record MuseumDonateRequest(Guid RequestId, int Slot, string? ItemId);
public record MuseumClaimRequest(Guid RequestId);
public record MuseumArrangeRequest(Guid RequestId, int Piece, int TileX, int TileY);
/// <summary>A donated piece and the museum table it stands on (map tile).</summary>
public record MuseumPlacement(int Piece, int X, int Y);
/// <summary>A museum reward just collected: an item (and how many), a recipe or a flag.</summary>
public record MuseumClaimed(string Key, string? ItemId, int Amount, string? Recipe, string? Flag);
