using System.Globalization;

public static partial class GameStateEndpoints
{
    private static void MapMineProgress(WebApplication app)
    {
        app.MapPost("/api/game/mine/arrive", async (HttpRequest request,
            MineArrivalRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                // The Skull Cavern (levels 121+) is reached through its door and its shafts skip floors.
                if (IsSkullCavernFloor(input.Floor))
                {
                    if (!doc.Progress.Milestones.Seen.Contains("skull_door"))
                        return "Hãy mở cửa Hang Đầu Lâu trước.";
                    if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, input.Floor.ToString(CultureInfo.InvariantCulture)))
                        return GameErrors.PositionNotSynced;
                    doc.DeepestMineFloor = Math.Max(doc.DeepestMineFloor, input.Floor);
                    return null;
                }
                if (input.Floor is < 1 or > 120 || doc.GameDay < EventCalendar.Value.Find("mine_open")!.day)
                    return "Mỏ chưa mở hoặc tầng không hợp lệ.";
                if (input.Floor <= doc.DeepestMineFloor) return null;
                if (input.Floor != doc.DeepestMineFloor + 1)
                    return "Hãy xuống mỏ lần lượt bằng thang.";
                string floor = input.Floor.ToString(CultureInfo.InvariantCulture);
                string source = input.Floor == 1 ? "Mine" :
                    (input.Floor - 1).ToString(CultureInfo.InvariantCulture);
                if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, floor) &&
                    !WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, source))
                    return GameErrors.PositionNotSynced;
                doc.DeepestMineFloor = input.Floor;
                return null;
            }));

        // GameLocation.breakStone / MineShaft.checkStoneForItems: the Mining experience of a broken mine
        // stone, by its kind, once per stone tile and floor visit (the drops are collected separately).
        // Trampled: a Dust Spirit's stomp, destroyObject(tile, null): the tile is broken for the visit but
        // nothing is given (no farmer, no checkStoneForItems).
        app.MapPost("/api/game/mine/stone", async (HttpRequest request, MineStoneRequest input, GameDb db, IItemCatalog items) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!(input.Floor is >= 1 and <= 120 or 77377 || IsSkullCavernFloor(input.Floor)) ||
                    input.Visit == 0 || input.TileX is < 0 or > 512 || input.TileY is < 0 or > 512)
                    return GameErrors.ResourceClaimInvalid;
                string floor = input.Floor.ToString(CultureInfo.InvariantCulture);
                // A Dust Spirit stomps wherever it hops, but only near a farmer on that floor (they chase).
                if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, floor, input.TileX, input.TileY,
                        input.Trampled ? TrampleReach : 6f))
                    return "Hãy lại gần hơn.";
                string location = floor + "#" + input.Visit.ToString(CultureInfo.InvariantCulture);
                string day = doc.GameDay.ToString(CultureInfo.InvariantCulture);
                if (db.ResourceClaims.Any(c => c.UserId == doc.UserId && c.Day == day && c.Location == location &&
                    c.TileX == input.TileX && c.TileY == input.TileY && c.ItemId == MineStoneClaim))
                    return GameErrors.ResourceCollected;
                var visitsToday = db.ResourceClaims.Where(c => c.UserId == doc.UserId && c.Day == day &&
                    c.Location.Contains("#")).Select(c => c.Location).Distinct().ToList();
                if (!visitsToday.Contains(location) && visitsToday.Count >= MaxMineVisitsPerDay)
                    return GameErrors.MineFloorLimit;
                if (input.Trampled && db.ResourceClaims.Count(c => c.UserId == doc.UserId && c.Day == day &&
                        c.Location == location && c.ItemId == MineStoneClaim && c.Amount == 0) >= MaxTrampledPerVisit)
                    return GameErrors.ResourceClaimInvalid;
                // Amount 0 marks a trampled stone: claimed, nothing given.
                db.ResourceClaims.Add(new ResourceClaim { UserId = doc.UserId, Day = day, Location = location,
                    TileX = input.TileX, TileY = input.TileY, ItemId = MineStoneClaim, Amount = input.Trampled ? 0 : 1 });
                if (input.Trampled) return null;
                GainExperience(doc, 3, MineStoneExperience(input.StoneIndex, input.Bonus));
                // GameLocation.breakStone: a secret note, into the bag as a monster's finds are; a full one leaves it behind.
                if (FindSecretNote(doc, 0.0075) is string note) GrantMineFinds(doc, items, [new ArtifactDigResult(note, 1)]);
                return null;
            }));

        // When knocked out in the mines, the farmer wakes at the entrance having
        // lost some gold (a fifth to a quarter, at most 5000g, rounded down to 100g) and, with a 25%
        // chance each, items from the backpack. Tools, the scythe, the Galaxy Sword and rings are kept.
        app.MapPost("/api/game/mine/knockout", async (HttpRequest request,
            MineKnockoutRequest input, GameDb db, IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (input.Floor is < 1 or > 120 && input.Floor != 77377 && !IsSkullCavernFloor(input.Floor)) return "Tầng mỏ không hợp lệ.";
                if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, input.Floor.ToString(CultureInfo.InvariantCulture)))
                    return GameErrors.PositionNotSynced;
                var random = new Random(HashCode.Combine(doc.UserId, doc.GameDay, input.RequestId));
                long low = doc.Money / 20, high = doc.Money / 4;
                long lost = Math.Min(high > low ? low + (long)(random.NextDouble() * (high - low)) : low, 5000);
                lost -= lost % 100;
                doc.Money = Math.Max(0, doc.Money - lost);
                // Event.command_minedeath: the list is replaced at each knockout (Marlon's recovery stock),
                // one entry per lost stack, from the last slot down; each stack goes with 0.25 - daily luck.
                doc.Progress.ItemsLostLastDeath.Clear();
                double loseChance = 0.25 - LuckOf(doc);
                foreach (var stack in doc.Inventory.OrderByDescending(stack => stack.Slot).ToList())
                {
                    if (!CanLoseInMine(stack, catalog) || random.NextDouble() >= loseChance) continue;
                    doc.Inventory.Remove(stack);
                    doc.Progress.ItemsLostLastDeath.Add(new StackEntry { ItemId = stack.ItemId, Amount = stack.Amount });
                }
                doc.Progress.LastMineKnockout = new MineKnockout(doc.GameDay, lost);
                return null;
            }));
    }

    private const string MineStoneClaim = "mine_stone";
    // A Dust Spirit's stomps (1% a landing) on one floor visit, and how far from the farmer it may be.
    private const int MaxTrampledPerVisit = 60;
    private const float TrampleReach = 24f;

    /// <summary>
    /// GameLocation.breakStone's howMuch for a mine stone (a Purple Stone 44 is reported as the gem node
    /// 2-14 it turned into). <paramref name="bonus"/> is the stone's extra roll: the Geologist's second gem
    /// on a gem node (which sets a smaller howMuch), the 8% coal of a 668/670 stone, and on an ordinary
    /// stone the ore roll of checkStoneForItems (gainExperience(3, 5)); ordinary stones give nothing else.
    /// </summary>
    public static int MineStoneExperience(int stoneIndex, bool bonus) => stoneIndex switch
    {
        2 => bonus ? 100 : 150,
        4 => bonus ? 50 : 80,
        6 => bonus ? 20 : 40,
        8 or 10 => bonus ? 8 : 16,
        12 => bonus ? 50 : 80,
        14 => bonus ? 20 : 40,
        75 => 8, 76 => 16, 77 => 32,
        25 => 5,
        95 => 18,
        290 or 850 => 12,
        668 or 670 or 845 or 846 or 847 => bonus ? 4 : 3,
        751 or 849 => 5,
        764 => 18,
        765 => 50,
        816 or 817 or 818 => 6,
        819 => 64,
        843 or 844 => 12,
        46 => 50,
        _ => bonus ? 5 : 0
    };

    /// <summary>Mine levels 121 and down are the Skull Cavern's floors.</summary>
    internal static bool IsSkullCavernFloor(int floor) => floor is >= 121 and <= 1120;

    public static bool CanLoseInMine(StackEntry stack, IItemCatalog catalog)
    {
        if (string.IsNullOrEmpty(stack.ItemId) || stack.Amount <= 0) return false;
        if (!catalog.TryGet(stack.ItemId, out var item)) return false;
        if (item.IsTool || item.Category == "Tool") return false;
        // Event.command_minedeath: tools are kept (the milk pail, shears, pan, rods, slingshots, the
        // trash can and scepter are Tools in the original), and of the melee weapons the Scythe and the
        // Galaxy Sword; rings are kept too.
        if (stack.ItemId is "weapon_47" or "weapon_4" or NecklaceId || stack.ItemId.StartsWith("tool_", StringComparison.Ordinal) ||
            stack.ItemId.StartsWith("rod_", StringComparison.Ordinal) || Slingshots.Contains(stack.ItemId)) return false;
        return !RingObjects.Contains(stack.ItemId);
    }

    // Object ids of the rings in Data/ObjectInformation (type "Ring").
    private static readonly HashSet<string> RingObjects = new(
        new[] { 516, 517, 518, 519, 520, 521, 522, 523, 524, 525, 526, 527, 528, 529, 530, 531, 532, 533, 534,
                801, 810, 811, 839, 859, 860, 861, 862, 863, 867, 868, 887, 888 }
            .Select(id => "object_" + id), StringComparer.Ordinal);
}

public sealed record MineArrivalRequest(Guid RequestId, int Floor);
public sealed record MineKnockoutRequest(Guid RequestId, int Floor);
/// <summary>A mine stone broken at (<paramref name="TileX"/>, <paramref name="TileY"/>) on a floor visit.</summary>
public sealed record MineStoneRequest(Guid RequestId, int Floor, int Visit, int TileX, int TileY, int StoneIndex, bool Bonus,
    bool Trampled = false);
/// <summary>Gold taken when knocked out in the mines on <paramref name="Day"/>.</summary>
public sealed record MineKnockout(int Day, long GoldLost);
/// <summary>An item bought back from Marlon: in the mailbox from <paramref name="ReadyDay"/>.</summary>
public sealed record RecoveredItem(string ItemId, int Amount, int ReadyDay);
/// <summary>Gold taken when passing out away from home at 2 AM, charged on the morning of <paramref name="Day"/>.</summary>
public sealed record PassOutCharge(int Day, long GoldLost, string Location);
