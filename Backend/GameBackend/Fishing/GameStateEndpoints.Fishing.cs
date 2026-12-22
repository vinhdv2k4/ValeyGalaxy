using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;

/// <summary>The farmer's rod as sent to the client.</summary>
public sealed record FishingRodStatus(int UpgradeLevel, string? Bait, int BaitAmount, string? Tackle, int TackleUses)
{
    public static FishingRodStatus Of(FishingRodState rod) =>
        new(rod.UpgradeLevel, rod.Bait?.ItemId, rod.Bait?.Amount ?? 0, rod.Tackle?.ItemId, rod.Tackle?.Uses ?? 0);
}

/// <param name="Amount">Fish on the line: two when Wild Bait doubles the catch.</param>
/// <param name="Gear">The bait and tackle this fish used, which shape the minigame.</param>
/// <param name="Pulled">Came up at once without the bobber bar (trash, algae, furniture); already in the bag.</param>
/// <param name="Size">The fish's length before the minigame (BobberBar.fishSize); it shrinks while the fish is out of the bar.</param>
/// <param name="Quality">BobberBar.fishQuality before a perfect catch lifts it.</param>
public sealed record FishingAttemptResponse(Guid AttemptId, string FishItemId, int Size, bool Treasure = false,
    int Amount = 1, FishingGearUse? Gear = null, FishingRodStatus? Rod = null, bool Pulled = false, int Quality = 0);
/// <summary>A fish bites: where the bobber is and when (FishingRod.DoFunction -> GameLocation.getFish).</summary>
/// <param name="Location">The map the farmer fishes on, as in their presence (a mine floor is its number).</param>
/// <param name="BobberX">The bobber's map tile.</param>
/// <param name="WaterDepth">FishingRod.clearWaterDistance (0-5), +1 when the bobber is in a fish splash spot.</param>
/// <param name="Minute">The client's clock in minutes after midnight (the server keeps no time of day).</param>
/// <param name="Splash">The bobber is in the fish splash spot (WaterDepth then holds its +1).</param>
public sealed record StartFishingRequest(string? Location, int BobberX, int BobberY, int WaterDepth, int Minute,
    bool Splash = false);
/// <param name="Size">The length at the end of the minigame; null or 0 keeps the rolled size.</param>
/// <param name="Perfect">The fish never left the bar (BobberBar.perfect).</param>
/// <param name="TreasureCaught">The chest of this attempt was reeled in during the minigame.</param>
public sealed record CatchFishRequest(Guid RequestId, Guid AttemptId, int? Size = null, bool Perfect = false,
    bool TreasureCaught = false);
/// <summary>The landed fish, returned once with the snapshot of the catch.</summary>
public sealed record FishCatchResult(string ItemId, int Size, int Quality, bool NewRecord, int Experience, int Amount);
/// <param name="ClearWaterDistance">Open water between bobber and shore when the fish bit (0-5).</param>
public sealed record FishingTreasureRequest(Guid RequestId, Guid AttemptId, int ClearWaterDistance);
/// <summary>Attaches the bait or tackle in <paramref name="Slot"/> to the rod.</summary>
public sealed record AttachFishingGearRequest(Guid RequestId, int Slot);
/// <param name="Part">"bait" or "tackle".</param>
public sealed record DetachFishingGearRequest(Guid RequestId, string? Part);

/// <summary>
/// Fishing: the server picks the fish (and whether a treasure chest swims with it) when the
/// farmer hooks it, uses up bait and tackle, and pays out the catch and the chest.
/// </summary>
public static partial class GameStateEndpoints
{
    private const int FishingSkill = 1;
    private static readonly TimeSpan MinimumReelTime = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan AttemptLifetime = TimeSpan.FromMinutes(10);

    private static void MapFishing(WebApplication app)
    {
        app.MapPost("/api/game/fish/start", StartFishing);
        app.MapPost("/api/game/fish/catch", CatchFish);
        app.MapPost("/api/game/fish/treasure", OpenFishingTreasure);
        app.MapPost("/api/game/fish/attach", async (HttpRequest request, AttachFishingGearRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => AttachGear(doc, input, catalog)));
        app.MapPost("/api/game/fish/detach", async (HttpRequest request, DetachFishingGearRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => DetachGear(doc, input, catalog)));
    }

    private static async Task<IResult> StartFishing(HttpRequest request, StartFishingRequest input, GameDb db,
        IItemCatalog catalog, FishingTreasureService treasures, IRandomSource random)
    {
        var userId = await AuthTokens.ResolveUserId(request, db);
        if (userId == null) return Results.Unauthorized();
        string location = input.Location ?? "";
        // The bobber lands at most a few tiles from the farmer (the longest cast is 7.5 tiles).
        if (location.Length == 0 || location.Length > 64 ||
            !WorldSessionEndpoints.IsPlayerNear(userId.Value, location, input.BobberX, input.BobberY, 10f) ||
            !WorldSessionEndpoints.TryGetPlayerTile(userId.Value, location, out int playerX, out int playerY))
            return Results.BadRequest(new ApiError("Bạn phải đứng gần chỗ thả câu."));
        await using var transaction = await db.BeginGameTransactionAsync();
        var state = await Load(db, userId.Value);
        var doc = Decode(state);
        if (!doc.Inventory.Any(s => s.ItemId == "fishing_rod" && s.Amount > 0))
            return Results.BadRequest(new ApiError("Cần có cần câu."));
        var now = DateTime.UtcNow;
        var latest = await db.FishingAttempts.AsNoTracking()
            .Where(a => a.UserId == userId).OrderByDescending(a => a.StartedUtc).FirstOrDefaultAsync();
        if (latest != null && latest.StartedUtc > now.AddSeconds(-8))
            return Results.BadRequest(new ApiError("Hãy đợi một chút rồi câu tiếp."));
        // Railroad.isTileFishable: the spa pond is frozen over in winter.
        if (location == "Railroad" && (Math.Max(1, doc.GameDay) - 1) / 28 % 4 == 3)
            return Results.BadRequest(new ApiError("Mùa đông không câu cá ở đây được."));
        bool submarine = location == "Submarine";
        if (submarine && !(SubmarineDives.TryGetValue(userId.Value, out int dove) && dove == doc.GameDay))
            return Results.BadRequest(new ApiError("Hãy lặn xuống đáy biển trước khi câu cá."));

        var rod = doc.Progress.FishingRod;
        // What is on the rod while the fish bites; it is used up once the catch is known.
        var gear = new FishingGearUse(rod.Bait?.ItemId, rod.Tackle?.ItemId, false);

        int fishingLevel = GameProgression.LevelFromExperience(doc.SkillExperience[FishingSkill]);
        double luck = LuckOf(doc);
        FishChoice choice;
        if (submarine)
        {
            // Submarine.getFish at the bottom of the sea: Blobfish, Spook Fish, Midnight Squid, Sea
            // Cucumber, Super Cucumber, Octopus; otherwise a Pearl (1%) or Seaweed, pulled up at once.
            string pick = SubmarineCatch(gear.Tackle == "object_856");
            choice = new FishChoice(pick, !pick.StartsWith("fish_", StringComparison.Ordinal));
        }
        else if (location == "Railroad" && NecklaceWaits(doc)) choice = new FishChoice(NecklaceId, true);
        else
        {
            // Game1.timeOfDay from the client's clock: 6:00 to 2:00.
            int minute = Math.Clamp(input.Minute, 360, 1560);
            var context = new FishChoiceContext(location, input.BobberX, input.BobberY, playerX, playerY,
                Math.Clamp(input.WaterDepth, 0, 6), minute / 60 * 100 + minute % 60,
                (Math.Max(1, doc.GameDay) - 1) / 28 % 4,
                DailyEvents.FarmWeather.IsRain(WeatherForDay(userId.Value, doc.GameDay)), fishingLevel,
                rod.UpgradeLevel, gear.Bait, gear.Tackle, doc.Progress.FishCaught.Keys, doc.Progress.Milestones.Seen,
                luck, doc.Inventory.Any(s => s.ItemId == ObjectItemIds.ForIndex(308)));
            choice = FishChooser.Choose(context, random, id => catalog.TryGet(id, out _));
            // getFish: where nothing bit, 8% for a secret note in place of the trash.
            if (choice.NothingBit && FindSecretNote(doc, 0.08) is string note) choice = new FishChoice(note, true);
        }
        if (!catalog.TryGet(choice.ItemId, out var selected))
            return Results.Json(new ApiError("Chưa tải được danh mục cá."), statusCode: StatusCodes.Status500InternalServerError);
        // FishingRod.doneFishing(consume): one bait for any catch, tackle wear only for a real fish.
        if (gear.Bait != null || gear.Tackle != null)
            gear = FishingGear.UseForOneFish(rod, junk: choice.Pulled);
        if (choice.Pulled)
        {
            if (!CanAdd(doc.Inventory, selected.Id, 1, selected.MaxStack, doc.BagSize))
                return Results.BadRequest(new ApiError(GameErrors.BagFull));
            // This request does not go through Change: the quests and orders hear of the catch here.
            var questMark = MarkQuests(doc);
            Add(doc.Inventory, selected.Id, 1, selected.MaxStack, doc.BagSize);
            if (selected.Id == NecklaceId) FindNecklace(doc);
            AfterQuestAction(doc, questMark, db);
            if (choice.SetFlag != null) doc.Progress.Milestones.Seen.Add(choice.SetFlag);
            // FishingRod.pullFishFromWater: junk gives max(1, (0 + 1) * 3 + 0 / 3) experience; furniture none.
            if (!selected.Id.StartsWith("furniture_", StringComparison.Ordinal)) GainExperience(doc, FishingSkill, 3);
            if (!await Persist(db, state, doc))
                return Results.Conflict(new ApiError(GameErrors.StateChanged));
            await transaction.CommitAsync();
            return Results.Ok(new FishingAttemptResponse(Guid.Empty, selected.Id, 0, false, 1, gear,
                FishingRodStatus.Of(rod), Pulled: true));
        }
        if ((gear.Bait != null || gear.Tackle != null) && !await Persist(db, state, doc))
            return Results.Conflict(new ApiError(GameErrors.StateChanged));
        int fishIndex = int.TryParse(selected.Id.AsSpan(5), out int parsedIndex) ? parsedIndex : -1;
        FishTable.TryGet(fishIndex, out var fishInfo);
        int clearWater = Math.Clamp(input.WaterDepth - (input.Splash ? 1 : 0), 0, 5);
        var (size, quality) = FishingGear.RollSizeAndQuality(fishInfo?.MinSize ?? 1, fishInfo?.MaxSize ?? 1,
            clearWater, fishingLevel, gear.Tackle, rod.UpgradeLevel == FishingGear.Training, random);
        var attempt = new FishingAttempt { Id = Guid.NewGuid(), UserId = userId.Value,
            // The rolled quality rides on the stored id ("fish_143@2"); the perfect lift is added on the catch.
            FishItemId = WithQuality(selected.Id, quality), Size = size, StartedUtc = now };
        db.FishingAttempts.Add(attempt);
        // The chest and the double catch are decided here, so the client cannot wish them into being.
        bool treasure = treasures.RollsTreasure(doc.Progress, luck, gear.Bait, gear.Tackle);
        if (treasure) db.FishingTreasures.Add(new FishingTreasure { AttemptId = attempt.Id, UserId = userId.Value });
        // BobberBar: Wild Bait doubles a non-legendary fish 25% + luck / 2 of the time, chest or not.
        bool doubleCatch = !FishChooser.IsLegendary(fishIndex) && gear.Bait == FishingGear.WildBait &&
            random.NextDouble() < 0.25 + luck / 2.0;
        if (doubleCatch) db.FishingCatchBonuses.Add(new FishingCatchBonus { AttemptId = attempt.Id, UserId = userId.Value, ExtraFish = 1 });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Results.Ok(new FishingAttemptResponse(attempt.Id, selected.Id, attempt.Size, treasure,
            doubleCatch ? 2 : 1, gear, FishingRodStatus.Of(rod), Quality: quality));
    }

    private static async Task<IResult> CatchFish(HttpRequest request, CatchFishRequest input, GameDb db,
        IItemCatalog catalog)
    {
        var userId = await AuthTokens.ResolveUserId(request, db);
        if (userId == null) return Results.Unauthorized();
        return await Change(request, db, input.RequestId, doc =>
        {
            var attempt = db.FishingAttempts.SingleOrDefault(a =>
                a.Id == input.AttemptId && a.UserId == userId.Value);
            if (attempt == null || attempt.ClaimedUtc != null || !IsReelable(attempt) ||
                db.FishingAttempts.Where(a => a.UserId == userId.Value)
                    .Max(a => (DateTime?)a.StartedUtc) != attempt.StartedUtc ||
                !catalog.TryGet(attempt.FishItemId, out var hooked) || hooked.Category != "Fish")
                return GameErrors.FishCatchInvalid;
            int amount = 1 + (db.FishingCatchBonuses.AsNoTracking()
                .SingleOrDefault(b => b.AttemptId == attempt.Id)?.ExtraFish ?? 0);
            string baseId = attempt.FishItemId.Split('@')[0];
            int rolledQuality = attempt.FishItemId.Contains('@') && int.TryParse(attempt.FishItemId.AsSpan(
                attempt.FishItemId.LastIndexOf('@') + 1), out int q) ? q : 0;
            bool pond = CaughtInPond(doc, attempt.Id);
            bool perfect = input.Perfect && !pond;
            int quality = FishingGear.QualityAfterCatch(rolledQuality, perfect);
            if (!catalog.TryGet(WithQuality(baseId, quality), out var fish)) fish = hooked;
            if (!CanAdd(doc.Inventory, fish.Id, amount, fish.MaxStack, doc.BagSize))
                return GameErrors.BagFull;
            Add(doc.Inventory, fish.Id, amount, fish.MaxStack, doc.BagSize);
            int index = int.TryParse(baseId.AsSpan(5), out int parsed) ? parsed : -1;
            FishTable.TryGet(index, out var info);
            // BobberBar: the size only shrinks while the fish is out of the bar, never below its minimum; an
            // imperfect catch at the maximum loses one.
            int size = Math.Clamp(input.Size is > 0 ? input.Size.Value : attempt.Size, Math.Min(info?.MinSize ?? 1, attempt.Size), attempt.Size);
            if (!perfect && info != null && size == info.MaxSize) size--;
            bool treasureCaught = input.TreasureCaught &&
                db.FishingTreasures.AsNoTracking().Any(t => t.AttemptId == attempt.Id);
            int experience = 0;
            bool record = false;
            if (!pond)
            {
                experience = FishingGear.CatchExperience(rolledQuality, info?.Difficulty ?? 0, treasureCaught, perfect,
                    FishChooser.IsLegendary(index));
                GainExperience(doc, FishingSkill, experience);
                record = GameProgression.RecordFish(doc.Progress, baseId, amount, size);
                QuestJournal.OnFishCaught(doc.Progress, baseId, amount);
                // FishingRod.doneFishing: Strings\UI:Chat_CaughtLegendaryFish through Multiplayer.globalChatInfoMessage.
                if (FishChooser.IsLegendary(index))
                    WorldAnnouncements.Post($"{WorldSessionEndpoints.DisplayNameOf(userId.Value) ?? "Một nông dân"} vừa câu được một con {FishChooser.LegendaryName(index)}!");
            }
            doc.FishCatch = new FishCatchResult(fish.Id, size, quality, record, experience, amount);
            attempt.ClaimedUtc = DateTime.UtcNow;
            return null;
        });
    }

    /// <summary>
    /// FishingRod.openTreasureMenuEndFunction: the chest opens once. Its stacks wait in a chest of their own that the
    /// ItemGrabMenu shows (source 3); see QuickMove and LeaveTreasure.
    /// </summary>
    private static async Task<IResult> OpenFishingTreasure(HttpRequest request, FishingTreasureRequest input,
        GameDb db, FishingTreasureService treasures, IItemCatalog catalog)
    {
        var userId = await AuthTokens.ResolveUserId(request, db);
        if (userId == null) return Results.Unauthorized();
        return await Change(request, db, input.RequestId, doc =>
        {
            var chest = db.FishingTreasures.SingleOrDefault(t =>
                t.AttemptId == input.AttemptId && t.UserId == userId.Value);
            var attempt = db.FishingAttempts.AsNoTracking().SingleOrDefault(a =>
                a.Id == input.AttemptId && a.UserId == userId.Value);
            if (chest == null || chest.ClaimedUtc != null || attempt == null || !IsReelable(attempt))
                return "Rương báu không hợp lệ hoặc đã hết hạn.";

            var progress = doc.Progress;
            bool foundArtifacts = HasFoundArtifacts(doc, catalog);
            var context = new TreasureLootContext(
                Math.Clamp(input.ClearWaterDistance, 0, 5),
                GameProgression.LevelFromExperience(doc.SkillExperience[FishingSkill]),
                (Math.Max(1, doc.GameDay) - 1) / 28 % 4,
                WorldSessionEndpoints.IsPlayerAtLocation(userId.Value, "Beach"),
                progress.SpecialItemsFound,
                LuckOf(doc),
                KnowsWildBait(progress),
                foundArtifacts,
                // Farmer.hasOrWillReceiveMail("lostBookFound"): sent with the first lost book found, until all 21.
                progress.LostBooksFound >= 1 && progress.LostBooksFound < 21,
                db.FishingCatchBonuses.AsNoTracking().Any(b => b.AttemptId == attempt.Id));
            var items = new List<TreasureItem>();
            // An older treasure that was never emptied (the game closed on it) falls to the ground first.
            if (LeaveTreasure(doc) is string stuck) return stuck;
            var box = new ChestEntry { Id = Guid.NewGuid(), Name = "Rương báu", Location = TreasureLocation };
            foreach (var (item, amount) in treasures.Open(context))
            {
                box.Slots.Add(new StackEntry { Slot = box.Slots.Count, ItemId = item.Id, Amount = amount });
                items.Add(new TreasureItem(item.Id, amount));
            }
            if (box.Slots.Count > 0) doc.Chests.Add(box);
            chest.ClaimedUtc = DateTime.UtcNow;
            doc.FishingTreasure = new FishingTreasureResult(items.ToArray());
            return null;
        });
    }

    /// <summary>Fiberglass and Iridium rods take the bait or tackle from a bag slot (swapping out the old one).</summary>
    private static string? AttachGear(StateDocument doc, AttachFishingGearRequest input, IItemCatalog catalog)
    {
        var rod = doc.Progress.FishingRod;
        var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
        if (stack == null || stack.Amount < 1) return "Ô túi đồ trống.";
        if (!doc.Inventory.Any(s => s.ItemId == "fishing_rod")) return "Bạn cần mang theo cần câu.";
        if (FishingGear.IsBait(stack.ItemId))
        {
            if (!FishingGear.HoldsBait(rod)) return "Cần câu này không gắn được mồi (cần Fiberglass trở lên).";
            if (rod.Bait != null && rod.Bait.ItemId == stack.ItemId)
            {
                int room = (catalog.TryGet(stack.ItemId, out var bait) ? bait.MaxStack : 999) - rod.Bait.Amount;
                int moved = Math.Min(room, stack.Amount);
                if (moved <= 0) return "Mồi trên cần đã đầy.";
                rod.Bait.Amount += moved;
                TakeFromSlot(doc, stack, moved);
                return null;
            }
            var previous = rod.Bait;
            rod.Bait = new StackEntry { ItemId = stack.ItemId, Amount = stack.Amount };
            doc.Inventory.Remove(stack);
            return ReturnToBag(doc, previous, input.Slot, catalog);
        }
        if (FishingGear.IsTackle(stack.ItemId))
        {
            if (!FishingGear.HoldsTackle(rod)) return "Chỉ cần câu Iridium mới gắn được phao.";
            var previous = SwapTackle(rod, stack.ItemId);
            TakeFromSlot(doc, stack, 1);
            return previous == null ? null : ReturnToBag(doc, previous, -1, catalog);
        }
        return "Món này không gắn được vào cần câu.";
    }

    /// <summary>The new tackle goes on before the wear of the old one is noted, so the two are not mixed up.</summary>
    private static StackEntry? SwapTackle(FishingRodState rod, string itemId)
    {
        var fresh = new FishingRodState { TakenOffWear = rod.TakenOffWear };
        fresh.PutOnTackle(itemId);
        var previous = rod.TakeOffTackle();
        rod.Tackle = fresh.Tackle;
        return previous;
    }

    /// <summary>Forgets the wear of tackle that was sold, thrown away or given.</summary>
    private static void ForgetTackleWear(StateDocument doc)
    {
        var rod = doc.Progress.FishingRod;
        if (rod.TakenOffWear.Count == 0) return;
        rod.ForgetWear(id => doc.Inventory.Where(stack => stack.ItemId == id).Sum(stack => stack.Amount) +
            doc.Chests.Sum(chest => chest.Slots.Where(stack => stack.ItemId == id).Sum(stack => stack.Amount)) +
            doc.Progress.FruitTreeDrops.Where(drop => drop.ItemId == id).Sum(drop => drop.Amount) +
            (doc.Progress.HeldItem is { } held && held.ItemId == id ? held.Amount : 0));
    }

    private static string? DetachGear(StateDocument doc, DetachFishingGearRequest input, IItemCatalog catalog)
    {
        var rod = doc.Progress.FishingRod;
        StackEntry? removed = input.Part switch
        {
            "bait" when rod.Bait != null => rod.Bait,
            "tackle" when rod.Tackle != null => new StackEntry { ItemId = rod.Tackle.ItemId, Amount = 1 },
            _ => null
        };
        if (removed == null) return "Cần câu không gắn món đó.";
        if (!catalog.TryGet(removed.ItemId, out var item) ||
            !CanAdd(doc.Inventory, removed.ItemId, removed.Amount, item.MaxStack, doc.BagSize))
            return GameErrors.BagFull;
        if (input.Part == "bait") rod.Bait = null; else rod.TakeOffTackle();
        Add(doc.Inventory, removed.ItemId, removed.Amount, item.MaxStack, doc.BagSize);
        return null;
    }

    /// <summary>Willy's rods upgrade the farmer's rod; a farmer without one gets it too.</summary>
    private static string? BuyFishingRod(StateDocument doc, string itemId, IItemCatalog catalog)
    {
        var offer = FishingGear.Rods.FirstOrDefault(rod => rod.Id == itemId);
        if (offer.Id == null) return "Cửa hàng này không bán món này.";
        var rod = doc.Progress.FishingRod;
        if (rod.UpgradeLevel >= offer.Level) return "Bạn đã có cần câu này hoặc tốt hơn.";
        if (GameProgression.LevelFromExperience(doc.SkillExperience[FishingSkill]) < offer.FishingLevel)
            return $"Cần cấp câu cá {offer.FishingLevel}.";
        if (doc.Money < offer.Price) return "Bạn không đủ tiền.";
        bool ownsRod = doc.Inventory.Any(s => s.ItemId == "fishing_rod") ||
            doc.Chests.Any(chest => chest.Slots.Any(s => s.ItemId == "fishing_rod"));
        if (!ownsRod)
        {
            if (!catalog.TryGet("fishing_rod", out var rodItem) ||
                !CanAdd(doc.Inventory, "fishing_rod", 1, rodItem.MaxStack, doc.BagSize))
                return GameErrors.BagFull;
            Add(doc.Inventory, "fishing_rod", 1, rodItem.MaxStack, doc.BagSize);
        }
        rod.UpgradeLevel = offer.Level;
        doc.Money -= offer.Price;
        return null;
    }

    private static Dictionary<string, int> FishShopStock(StateDocument doc) =>
        FishingGear.ShopStock(doc.Progress.FishingRod,
            GameProgression.LevelFromExperience(doc.SkillExperience[FishingSkill]));

    private static void TakeFromSlot(StateDocument doc, StackEntry stack, int amount)
    {
        stack.Amount -= amount;
        if (stack.Amount <= 0) doc.Inventory.Remove(stack);
    }

    /// <summary>Puts a detached bait or tackle back, preferring the slot it was swapped from.</summary>
    private static string? ReturnToBag(StateDocument doc, StackEntry? entry, int preferredSlot, IItemCatalog catalog)
    {
        if (entry == null) return null;
        if (!catalog.TryGet(entry.ItemId, out var item)) return "Vật phẩm không hợp lệ.";
        if (preferredSlot >= 0 && doc.Inventory.All(s => s.Slot != preferredSlot))
        {
            doc.Inventory.Add(new StackEntry { Slot = preferredSlot, ItemId = entry.ItemId, Amount = entry.Amount });
            return null;
        }
        if (!CanAdd(doc.Inventory, entry.ItemId, entry.Amount, item.MaxStack, doc.BagSize))
            return GameErrors.BagFull;
        Add(doc.Inventory, entry.ItemId, entry.Amount, item.MaxStack, doc.BagSize);
        return null;
    }

    /// <summary>Unique weapons and artifacts are remembered once found (lost books go to the library).</summary>
    private static void RecordFind(PlayerProgress progress, ItemDefinition item)
    {
        if (item.Id is "weapon_14" or "weapon_51") progress.SpecialItemsFound.Add(int.Parse(item.Id[7..]));
        if (GameObjectData.IsArtifact(item)) progress.ArtifactsFound.Add(GameObjectData.IndexOf(item));
    }

    /// <summary>Farmer.archaeologyFound: remembered finds, or any artifact held, stored or shipped.</summary>
    private static bool HasFoundArtifacts(StateDocument doc, IItemCatalog catalog)
    {
        if (doc.Progress.ArtifactsFound.Count > 0) return true;
        bool IsArtifact(string id) => catalog.TryGet(id, out var item) && GameObjectData.IsArtifact(item);
        return doc.Inventory.Any(s => IsArtifact(s.ItemId)) ||
               doc.Chests.Any(chest => chest.Slots.Any(s => IsArtifact(s.ItemId))) ||
               doc.Progress.BasicShipped.Keys.Any(id => GameObjectData.TryGet(id, out var info) && info.IsArtifact);
    }

    /// <summary>The Wild Bait recipe: learned or crafted, or Linus's 4-heart letter.</summary>
    private static bool KnowsWildBait(PlayerProgress progress) =>
        progress.CraftedRecipes.Contains("Wild Bait") || progress.LearnedShopRecipes.Contains("Wild Bait") ||
        progress.FriendshipPoints.GetValueOrDefault("Linus") >= 1000;

    /// <summary>The minigame has had time to be played, and the attempt has not gone stale.</summary>
    private static bool IsReelable(FishingAttempt attempt)
    {
        var now = DateTime.UtcNow;
        return attempt.StartedUtc <= now - MinimumReelTime && attempt.StartedUtc >= now - AttemptLifetime;
    }
}
