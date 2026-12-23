using System.Text.Json;

public sealed record BundleRequest(Guid RequestId, int Bundle, int Slot = -1, bool ToHand = false);
/// <summary>JunimoNoteMenu.partialDonationComponents: the stacks laid in one slot of the bundle page so far.</summary>
public sealed class BundlePartial
{
    public int Bundle { get; set; }
    public int Ingredient { get; set; }
    public List<StackEntry> Stacks { get; set; } = new();
}
public sealed record BundlePartialStatus(int Bundle, int Ingredient, int Amount);
public sealed record BundleIngredientStatus(string ItemId, int Amount, int Quality, bool Done);
public sealed record BundleStatus(int Index, string Name, string Season, int Color, int Required, string? RewardId, int RewardAmount,
    int Gold, BundleIngredientStatus[] Ingredients, bool Complete);
public sealed record BundleAreaStatus(int Area, string RoomId, string Name, BundleStatus[] Bundles, bool Complete, bool NoteVisible);
/// <param name="CanRead">"canReadJunimoText": the Wizard has taught the farmer to read the notes.</param>
/// <param name="Missing">The note in the abandoned JojaMart (area 6), or null while it cannot be reached.</param>
public sealed record CommunityBundleStatus(BundleAreaStatus[] Areas, int[] PendingRewards, bool CanRead = false,
    BundlePartialStatus? Partial = null, BundleAreaStatus? Missing = null);

/// <summary>
/// The Community Center bundles: each bundle lists ingredients (item, amount,
/// minimum quality), how many are required, a colour and a reward. Finishing every bundle of an
/// area restores that room.
/// </summary>
public static partial class GameStateEndpoints
{
    private sealed record BundleIngredient(string ItemId, int Amount, int Quality);
    private sealed record BundleDefinition(int Index, int Area, string Name, string Season, int Color, int Required,
        string? RewardId, int RewardAmount, int Gold, BundleIngredient[] Ingredients);

    private static readonly (string Key, string RoomId, string Name)[] BundleAreas =
    {
        ("Pantry", "pantry", "Nhà Kho"), ("Crafts Room", "crafts", "Phòng Thủ Công"), ("Fish Tank", "fish", "Bể Cá"),
        ("Boiler Room", "boiler", "Phòng Lò Hơi"), ("Vault", "vault", "Két Sắt"), ("Bulletin Board", "bulletin", "Bảng Thông Báo")
    };

    /// <summary>CommunityCenter.AREA_AbandonedJojaMart and its only bundle, "The Missing".</summary>
    private const int AbandonedArea = 6;
    private const int MissingBundle = 36;

    /// <summary>CommunityCenter.getNotePosition, with the board under the bulletin's note, and the tile of its reach.</summary>
    private static readonly (int X, int Y)[] NoteTiles = [(14, 5), (14, 23), (40, 10), (63, 14), (55, 6), (46, 11), (8, 8)];
    /// <summary>CommunityCenter.missedRewardsChestTile.</summary>
    private const int MissedRewardsX = 22, MissedRewardsY = 10;
    /// <summary>Tiles from the note: one to reach it, the rest covers presence lag.</summary>
    private const float NoteReach = 3.5f;

    private static readonly Dictionary<string, string> BundleNames = new(StringComparer.Ordinal)
    {
        ["Spring Crops"] = "Nông sản mùa xuân", ["Summer Crops"] = "Nông sản mùa hè", ["Fall Crops"] = "Nông sản mùa thu",
        ["Quality Crops"] = "Nông sản chất lượng", ["Animal"] = "Vật nuôi", ["Artisan"] = "Thủ công",
        ["Spring Foraging"] = "Hái lượm mùa xuân", ["Summer Foraging"] = "Hái lượm mùa hè", ["Fall Foraging"] = "Hái lượm mùa thu",
        ["Winter Foraging"] = "Hái lượm mùa đông", ["Construction"] = "Xây dựng", ["Exotic Foraging"] = "Hái lượm hiếm",
        ["River Fish"] = "Cá sông", ["Lake Fish"] = "Cá hồ", ["Ocean Fish"] = "Cá biển", ["Night Fishing"] = "Câu đêm",
        ["Specialty Fish"] = "Cá đặc biệt", ["Crab Pot"] = "Lồng bẫy cua", ["Blacksmith's"] = "Thợ rèn",
        ["Geologist's"] = "Nhà địa chất", ["Adventurer's"] = "Nhà thám hiểm", ["Chef's"] = "Đầu bếp",
        ["Field Research"] = "Khảo sát thực địa", ["Enchanter's"] = "Phù thủy", ["Dye"] = "Thuốc nhuộm", ["Fodder"] = "Thức ăn gia súc",
        ["The Missing"] = "Mảnh ghép còn thiếu"
    };

    private static readonly Lazy<BundleDefinition[]> BundleData = new(LoadBundles);

    private static BundleDefinition[] LoadBundles()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "Bundles.json");
        var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new();
        var result = new List<BundleDefinition>();
        foreach (var (key, value) in raw)
        {
            string[] keyParts = key.Split('/');
            int area = keyParts[0] == "Abandoned Joja Mart" ? AbandonedArea : Array.FindIndex(BundleAreas, entry => entry.Key == keyParts[0]);
            if (area < 0 || keyParts.Length < 2 || !int.TryParse(keyParts[1], out int index)) continue;
            string[] fields = value.Split('/');
            if (fields.Length < 4) continue;
            string[] reward = fields[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string? rewardId = reward.Length >= 2 ? reward[0] switch
            {
                "BO" => "big_craftable_" + reward[1],
                _ => BundleItemId(reward[1])
            } : null;
            // 1.5's River Fish gives 30 Bait (O 685 30); Deluxe Bait came with 1.6, whose data this is.
            if (rewardId == "object_DeluxeBait") rewardId = BundleItemId("685");
            int rewardAmount = reward.Length >= 3 && int.TryParse(reward[2], out int amount) ? amount : 1;
            string[] tokens = fields[2].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var ingredients = new List<BundleIngredient>();
            int gold = 0;
            for (int i = 0; i + 2 < tokens.Length; i += 3)
            {
                if (tokens[i] == "-1") { gold = int.Parse(tokens[i + 1]); continue; }
                ingredients.Add(new(BundleItemId(tokens[i]), int.Parse(tokens[i + 1]), int.Parse(tokens[i + 2])));
            }
            int color = int.TryParse(fields[3], out int c) ? c : 0;
            int required = fields.Length > 4 && int.TryParse(fields[4], out int r) ? r : ingredients.Count;
            string name = BundleNames.TryGetValue(fields[0], out string? vietnamese) ? vietnamese : fields[0];
            string season = Array.Find(SeasonNames, entry => fields[0].Contains(entry, StringComparison.OrdinalIgnoreCase)) ?? "";
            result.Add(new(index, area, name, season, color, required, rewardId, rewardAmount, gold, ingredients.ToArray()));
        }
        return result.OrderBy(bundle => bundle.Area).ThenBy(bundle => bundle.Index).ToArray();
    }

    private static readonly string[] SeasonNames = ["spring", "summer", "fall", "winter"];

    private static string BundleItemId(string token) => ObjectItemIds.ForIndex(token);

    /// <summary>Fish are kept as "fish_N" in the bag; bundles name them by object number.</summary>
    private static bool BundleItemMatches(string ingredientId, string stackId)
    {
        string baseId = RecipeIngredients.BaseId(stackId);
        if (baseId == ingredientId) return true;
        return ingredientId.StartsWith("object_", StringComparison.Ordinal) && baseId == "fish_" + ingredientId[7..];
    }

    private static void MapBundles(WebApplication app)
    {
        void Map(string action, Func<StateDocument, BundleRequest, IItemCatalog, string?> act) =>
            app.MapPost("/api/game/bundles/" + action, async (HttpRequest request, BundleRequest input, GameDb db,
                IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => act(doc, input, catalog)));
        Map("read", (doc, input, _) => ReadJunimoNote(doc, input.Bundle));
        Map("donate", DonateToBundle);
        Map("take-one", TakeOneFromBundle);
        Map("return", ReturnFromBundle);
        Map("purchase", (doc, input, _) => PurchaseBundle(doc, input));
        Map("claim", ClaimBundleReward);
    }

    /// <summary>"canReadJunimoText" (the Wizard's scene); a save that has bundles filled from before it was asked for reads on.</summary>
    private static bool CanReadJunimo(StateDocument doc) => doc.Progress.DailyEvents.ContainsKey("junimo_language") ||
        doc.Progress.BundlesComplete.Count > 0 || doc.Progress.BundleDonations.Count > 0;

    /// <summary>CommunityCenter.numberOfCompleteBundles.</summary>
    private static int CompleteBundles(StateDocument doc) =>
        BundleData.Value.Count(bundle => bundle.Area != AbandonedArea && BundleComplete(doc, bundle));

    /// <summary>CommunityCenter.shouldNoteAppearInArea: not in a restored room, and the others open as bundles are finished.</summary>
    private static bool NoteVisible(StateDocument doc, int area)
    {
        if (area == AbandonedArea) return AbandonedMartOpen(doc);
        if (AreaRestored(doc, area)) return false;
        int complete = CompleteBundles(doc);
        return area switch { 1 => true, 0 or 2 => complete > 0, 3 => complete > 1, 5 => complete > 2, 4 => complete > 3, _ => false };
    }

    /// <summary>The farmer stands at the note of a room (a restored room's reward only while its page is still open).</summary>
    private static bool AtNote(StateDocument doc, int area) => WorldSessionEndpoints.IsPlayerNear(doc.UserId,
        area == AbandonedArea ? AbandonedMart : "CommunityCenter", NoteTiles[area].X, NoteTiles[area].Y, NoteReach);

    private static string? BundleAccessError(StateDocument doc, int area) =>
        area != AbandonedArea && JojaMemberArrived(doc) ? "Bạn đã là thành viên Joja; các Junimo không còn nhận đồ nữa." :
        area != AbandonedArea && !doc.Progress.DailyEvents.ContainsKey("community_center") || !AtNote(doc, area)
            ? "Hãy đến bảng Junimo trong Nhà văn hóa." :
        !NoteVisible(doc, area) ? "Ở đây không có tờ giấy nào của Junimo." : null;

    /// <summary>
    /// JunimoNoteMenu.setUpMenu: the first note opened ends "Rat Problem" and has the Wizard write for tomorrow
    /// ("seenJunimoNote", "wizardJunimoNote"); the one in the abandoned JojaMart is remembered for the inventory page.
    /// </summary>
    private static string? ReadJunimoNote(StateDocument doc, int area)
    {
        if (area is < 0 or > AbandonedArea) return "Bảng Junimo không hợp lệ.";
        if (BundleAccessError(doc, area) is string error) return error;
        doc.Progress.DailyEvents.TryAdd("junimo_scroll", doc.GameDay);
        if (area == AbandonedArea) doc.Progress.Milestones.Seen.Add("hasSeenAbandonedJunimoNote");
        return null;
    }

    private static bool AreaRestored(StateDocument doc, int area) => area == AbandonedArea
        ? doc.Progress.BundlesComplete.Contains(MissingBundle)
        : doc.Progress.Milestones.Rooms.Contains(BundleAreas[area].RoomId);

    private static bool BundleComplete(StateDocument doc, BundleDefinition bundle) =>
        AreaRestored(doc, bundle.Area) || doc.Progress.BundlesComplete.Contains(bundle.Index);

    private static void FinishBundle(StateDocument doc, BundleDefinition bundle)
    {
        doc.Progress.BundlesComplete.Add(bundle.Index);
        if (bundle.RewardId != null) doc.Progress.BundleRewardsPending.Add(bundle.Index);
        // AbandonedJojaMart.restoreAreaCutscene: the Junimos build the theater tonight.
        if (bundle.Area == AbandonedArea) BuildMovieTheater(doc, joja: false);
        else if (BundleData.Value.Where(other => other.Area == bundle.Area).All(other => BundleComplete(doc, other)))
            doc.Progress.Milestones.Rooms.Add(BundleAreas[bundle.Area].RoomId);
    }

    /// <summary>Bundle.IsValidItemForThisIngredientDescription.</summary>
    private static bool BundleTakes(StateDocument doc, BundleDefinition bundle, int ingredient, string itemId) =>
        !(doc.Progress.BundleDonations.TryGetValue(bundle.Index, out var done) && done.Contains(ingredient)) &&
        RecipeIngredients.Quality(itemId) >= bundle.Ingredients[ingredient].Quality &&
        BundleItemMatches(bundle.Ingredients[ingredient].ItemId, itemId);

    /// <summary>The bundle of a request the farmer can fill here and now, or why not.</summary>
    private static string? OpenBundle(StateDocument doc, int index, out BundleDefinition bundle)
    {
        bundle = BundleData.Value.FirstOrDefault(item => item.Index == index)!;
        if (bundle == null) return "Gói này không tồn tại.";
        if (BundleAccessError(doc, bundle.Area) is string access) return access;
        if (!CanReadJunimo(doc)) return "Bạn chưa đọc được chữ của Junimo.";
        return BundleComplete(doc, bundle) ? "Gói này đã hoàn thành." : null;
    }

    /// <summary>
    /// JunimoNoteMenu.receiveLeftClick on a slot with an item on the cursor (or from the bag's <c>Slot</c>). A stack that
    /// fills an ingredient goes in at once (Bundle.tryToDepositThisItem). A smaller one stays in the slot until it is full
    /// (HandlePartialDonation), when the bag and the cursor hold enough of it together.
    /// </summary>
    private static string? DonateToBundle(StateDocument doc, BundleRequest input, IItemCatalog catalog)
    {
        if (OpenBundle(doc, input.Bundle, out var bundle) is string closed) return closed;
        if (bundle.Gold > 0) return "Gói này không nhận vật phẩm.";
        var stack = input.Slot < 0 ? doc.Progress.HeldItem : doc.Inventory.Find(s => s.Slot == input.Slot);
        if (stack == null || stack.Amount <= 0) return "Ô này đang trống.";
        var partial = doc.Progress.BundlePartial;
        if (partial != null && partial.Bundle != bundle.Index) return "Hãy lấy lại món đang đặt dở trước.";
        int match = -1, first = -1;
        for (int i = 0; i < bundle.Ingredients.Length; i++)
        {
            if (partial != null && partial.Ingredient != i || !BundleTakes(doc, bundle, i, stack.ItemId)) continue;
            if (first < 0) first = i;
            if (partial == null && stack.Amount >= bundle.Ingredients[i].Amount) { match = i; break; }
        }
        if (first < 0) return "Gói này không cần vật phẩm đó.";
        if (match >= 0) Take(bundle.Ingredients[match].Amount);
        else
        {
            int needed = bundle.Ingredients[first].Amount, laid = partial?.Stacks.Sum(entry => entry.Amount) ?? 0;
            long total = laid + doc.Inventory.Where(entry => BundleTakes(doc, bundle, first, entry.ItemId)).Sum(entry => (long)entry.Amount) +
                (doc.Progress.HeldItem is { } held && BundleTakes(doc, bundle, first, held.ItemId) ? held.Amount : 0);
            if (total < needed) return "Chưa đủ số lượng cho gói này.";
            partial ??= doc.Progress.BundlePartial = new BundlePartial { Bundle = bundle.Index, Ingredient = first };
            int put = Math.Min(needed - laid, stack.Amount);
            var same = partial.Stacks.Find(entry => entry.ItemId == stack.ItemId);
            if (same != null) same.Amount += put;
            else partial.Stacks.Add(new StackEntry { Slot = -1, ItemId = stack.ItemId, Amount = put });
            partial.Stacks.Sort((a, b) => b.Amount.CompareTo(a.Amount));
            Take(put);
            if (laid + put < needed) return null;
            match = first;
            doc.Progress.BundlePartial = null;
        }
        if (!doc.Progress.BundleDonations.TryGetValue(bundle.Index, out var donated))
            doc.Progress.BundleDonations[bundle.Index] = donated = new List<int>();
        donated.Add(match);
        if (donated.Count < bundle.Required) return null;
        FinishBundle(doc, bundle);
        // checkIfBundleIsComplete: what is left on the cursor goes back into the bag.
        StowHeldItem(doc, catalog);
        return null;

        void Take(int amount)
        {
            stack.Amount -= amount;
            if (stack.Amount > 0) return;
            if (input.Slot < 0) doc.Progress.HeldItem = null;
            else doc.Inventory.Remove(stack);
        }
    }

    /// <summary>JunimoNoteMenu.receiveRightClick on the slot being filled: one of it back on the cursor.</summary>
    private static string? TakeOneFromBundle(StateDocument doc, BundleRequest input, IItemCatalog catalog)
    {
        if (doc.Progress.BundlePartial is not { Stacks.Count: > 0 } partial) return "Ô này đang trống.";
        var from = partial.Stacks[0];
        var held = doc.Progress.HeldItem;
        if (held == null) doc.Progress.HeldItem = new StackEntry { Slot = -1, ItemId = from.ItemId, Amount = 1 };
        else if (held.ItemId == from.ItemId && catalog.TryGet(held.ItemId, out var item) && held.Amount < Math.Max(1, item.MaxStack)) held.Amount++;
        else return "Hãy đặt món đang cầm xuống trước.";
        if (--from.Amount == 0) partial.Stacks.RemoveAt(0);
        if (partial.Stacks.Count == 0) doc.Progress.BundlePartial = null;
        return null;
    }

    /// <summary>JunimoNoteMenu.ReturnPartialDonations: the first stack to the cursor (<c>ToHand</c>), the others into the bag.</summary>
    private static string? ReturnFromBundle(StateDocument doc, BundleRequest input, IItemCatalog catalog)
    {
        ReturnPartialDonation(doc, catalog, input.ToHand);
        return null;
    }

    /// <summary>Utility.CollectOrDrop for each stack; what neither fits the bag nor can lie on the ground stays in the slot.</summary>
    private static void ReturnPartialDonation(StateDocument doc, IItemCatalog catalog, bool toHand)
    {
        if (doc.Progress.BundlePartial is not { } partial) return;
        foreach (var stack in partial.Stacks.ToList())
        {
            if (toHand && doc.Progress.HeldItem == null)
            {
                doc.Progress.HeldItem = OnCursor(stack);
                partial.Stacks.Remove(stack);
                continue;
            }
            int max = catalog.TryGet(stack.ItemId, out var item) ? Math.Max(1, item.MaxStack) : 999;
            stack.Amount -= PutInto(doc.Inventory, doc.BagSize, stack.ItemId, stack.Amount, max);
            if (stack.Amount == 0 || DropHeldItem(doc, stack)) partial.Stacks.Remove(stack);
        }
        if (partial.Stacks.Count == 0) doc.Progress.BundlePartial = null;
    }

    private static string? PurchaseBundle(StateDocument doc, BundleRequest input)
    {
        if (OpenBundle(doc, input.Bundle, out var bundle) is string closed) return closed;
        if (bundle.Gold <= 0) return "Gói này không mua bằng tiền.";
        if (doc.Money < bundle.Gold) return GameErrors.NotEnoughMoney;
        doc.Spend(bundle.Gold, MoneyReason.Community);
        FinishBundle(doc, bundle);
        return null;
    }

    /// <summary>
    /// ItemGrabMenu over a room's rewards (JunimoNoteMenu.openRewardsMenu, or the chest of missed rewards once the room is
    /// restored): one is taken at a time, and with a full bag it stays on the cursor.
    /// </summary>
    private static string? ClaimBundleReward(StateDocument doc, BundleRequest input, IItemCatalog catalog)
    {
        var bundle = BundleData.Value.FirstOrDefault(item => item.Index == input.Bundle);
        var pending = doc.Progress.BundleRewardsPending;
        if (bundle?.RewardId == null || !pending.Contains(bundle.Index)) return "Không có phần thưởng nào.";
        if (!AtNote(doc, bundle.Area) && !(AreaRestored(doc, bundle.Area) &&
                WorldSessionEndpoints.IsPlayerNear(doc.UserId, "CommunityCenter", MissedRewardsX, MissedRewardsY, NoteReach)))
            return "Hãy đến bảng Junimo trong Nhà văn hóa.";
        if (!catalog.TryGet(bundle.RewardId, out var item)) return "Phần thưởng này chưa được cấu hình.";
        if (CanAdd(doc.Inventory, item.Id, bundle.RewardAmount, item.MaxStack, doc.BagSize))
            Add(doc.Inventory, item.Id, bundle.RewardAmount, item.MaxStack, doc.BagSize);
        else if (doc.Progress.HeldItem == null)
            doc.Progress.HeldItem = new StackEntry { Slot = -1, ItemId = item.Id, Amount = bundle.RewardAmount };
        else return "Túi đồ đã đầy.";
        pending.Remove(bundle.Index);
        return null;
    }

    private static CommunityBundleStatus BundleStatusFor(StateDocument doc)
    {
        BundleAreaStatus Area(int area, string roomId, string name) => new(area, roomId, name,
            BundleData.Value.Where(bundle => bundle.Area == area).Select(bundle =>
            {
                bool complete = BundleComplete(doc, bundle);
                var donated = doc.Progress.BundleDonations.GetValueOrDefault(bundle.Index) ?? new List<int>();
                return new BundleStatus(bundle.Index, bundle.Name, bundle.Season, bundle.Color, bundle.Required, bundle.RewardId,
                    bundle.RewardAmount, bundle.Gold,
                    bundle.Ingredients.Select((ingredient, i) => new BundleIngredientStatus(ingredient.ItemId,
                        ingredient.Amount, ingredient.Quality, complete || donated.Contains(i))).ToArray(), complete);
            }).ToArray(), AreaRestored(doc, area), NoteVisible(doc, area));
        var partial = doc.Progress.BundlePartial;
        return new(BundleAreas.Select((entry, area) => Area(area, entry.RoomId, entry.Name)).ToArray(),
            doc.Progress.BundleRewardsPending.ToArray(), CanReadJunimo(doc),
            partial == null ? null : new(partial.Bundle, partial.Ingredient, partial.Stacks.Sum(stack => stack.Amount)),
            AbandonedMartOpen(doc) || AreaRestored(doc, AbandonedArea) ? Area(AbandonedArea, "abandoned", "JojaMart bỏ hoang") : null);
    }
}
