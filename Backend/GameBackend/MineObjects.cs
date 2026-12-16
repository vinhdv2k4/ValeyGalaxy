using System.Globalization;

/// <summary>
/// The objects of a mine floor that give items: breakable barrels (BreakableContainer.releaseContents),
/// the floor's spawned minerals and mushrooms (MineShaft.getRandomItemForThisLevel, the mushroom floors)
/// and the dirt hoed for buried items (MineShaft.checkForBuriedItem). The floor is laid out by the client;
/// the server checks the floor, the reach, one claim per tile and floor visit, and rolls what comes out.
/// </summary>
public static partial class GameStateEndpoints
{
    private const string MineBarrelClaim = "mine_barrel";
    private const string MineDigClaim = "mine_dig";
    private const string MineForageClaim = "mine_forage";
    // populateLevel lays at most Next(5) + luck * 20 edge barrels and 40% of the barrel platforms
    // (tile 257); 1/400 of the open floor holds an item. Caps per floor visit against made-up tiles.
    private const int MaxMineBarrelsPerVisit = 40;
    private const int MaxMineForagePerVisit = 30;
    private const int MaxMineDigsPerVisit = 120;

    private static void MapMineObjects(WebApplication app)
    {
        app.MapPost("/api/game/mine/barrel", async (HttpRequest request, MineObjectRequest input, GameDb db,
            IItemCatalog items) =>
            await Change(request, db, input.RequestId, doc =>
            {
                // populateLevel: barrels on floors that are not every tenth (the Skull Cavern and quarry too).
                bool floorOk = input.Floor is >= 1 and < 120 && input.Floor % 10 != 0 || input.Floor == 77377 ||
                    IsSkullCavernFloor(input.Floor);
                string? error = ClaimMineTile(db, doc, input, floorOk, MineBarrelClaim, 3f, MaxMineBarrelsPerVisit);
                if (error != null) return error;
                // releaseContents on a platform: updateMineLevelData(0, -1), so it does not come back.
                if (input.Platform && doc.Progress.MinePlatformBarrels.TryGetValue(input.Floor, out int left))
                    doc.Progress.MinePlatformBarrels[input.Floor] = Math.Max(0, left - 1);
                var finds = BarrelContents(input.Floor, input.TileX, input.TileY, doc.GameDay,
                    doc.DeepestMineFloor >= 120, new Random(HashCode.Combine(doc.UserId, input.RequestId)));
                return GrantMineFinds(doc, items, finds);
            }));

        // populateLevel on a floor's first visit ever: each platform barrel laid is counted
        // (updateMineLevelData(0)); later visits lay no more than are left (canAdd(0, n)).
        app.MapPost("/api/game/mine/platforms", async (HttpRequest request, MinePlatformsRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (!(input.Floor is >= 1 and < 120 || input.Floor == 77377 || IsSkullCavernFloor(input.Floor)) ||
                    input.Count is < 0 or > MaxMineBarrelsPerVisit)
                    return GameErrors.ResourceClaimInvalid;
                if (!WorldSessionEndpoints.IsPlayerAtLocation(doc.UserId, input.Floor.ToString(CultureInfo.InvariantCulture)))
                    return GameErrors.PositionNotSynced;
                doc.Progress.MinePlatformBarrels.TryAdd(input.Floor, input.Count);
                return null;
            }));

        app.MapPost("/api/game/mine/dig", async (HttpRequest request, MineObjectRequest input, GameDb db,
            IItemCatalog items) =>
            await Change(request, db, input.RequestId, doc =>
            {
                // Hoe.DoFunction: the Diggable dirt of a mine floor, not in the quarry.
                bool floorOk = input.Floor is >= 1 and <= 120 || IsSkullCavernFloor(input.Floor);
                string? error = ClaimMineTile(db, doc, input, floorOk, MineDigClaim, 2.5f, MaxMineDigsPerVisit);
                if (error != null) return error;
                bool lostBookMail = doc.Progress.LostBooksFound > 0;
                var finds = BuriedMineItem(input.Floor, lostBookMail, doc.Progress.LostBooksFound,
                    new Random(HashCode.Combine(doc.UserId, input.RequestId)));
                if (finds.Count == 1 && finds[0].ItemId == LostBookId)
                {
                    // A lost book goes straight to the library: no room in the bag needed.
                    doc.Progress.LostBooksFound = Math.Min(LostBooks, doc.Progress.LostBooksFound + 1);
                    doc.MineFinds = finds.ToArray();
                    return null;
                }
                return GrantMineFinds(doc, items, finds);
            }));

        app.MapPost("/api/game/mine/forage", async (HttpRequest request, MineForageRequest input, GameDb db,
            IItemCatalog items) =>
            await Change(request, db, input.RequestId, doc =>
            {
                var tile = new MineObjectRequest(input.RequestId, input.Floor, input.Visit, input.TileX, input.TileY);
                bool floorOk = MineFloorItems(input.Floor).Contains(input.ItemId ?? "");
                string? error = ClaimMineTile(db, doc, tile, floorOk, MineForageClaim, 2.5f, MaxMineForagePerVisit);
                if (error != null) return error;
                // GameLocation.checkAction on a spawned object: the mushrooms are forage (quality, the
                // Gatherer's second one, 7 Foraging experience); the quartz is picked up as it is.
                bool forage = input.ItemId is "object_420" or "object_422";
                var (quality, amount) = forage ? ForageQualityAndAmount(doc, input.TileX, input.TileY) : (0, 1);
                error = GrantMineFinds(doc, items, [new ArtifactDigResult(WithQuality(input.ItemId!, quality), amount)]);
                if (error != null) return error;
                if (forage) GainExperience(doc, 2, 7 * amount);
                return null;
            }));
    }

    /// <summary>
    /// Checks a mine floor tile can be claimed once on this floor visit (the floor, the farmer's reach,
    /// the day's floor visits, the per-visit cap of the kind) and records the claim.
    /// </summary>
    private static string? ClaimMineTile(GameDb db, StateDocument doc, MineObjectRequest input, bool floorOk,
        string kind, float reach, int perVisit)
    {
        if (!floorOk || input.Visit == 0 || input.TileX is < 0 or > 512 || input.TileY is < 0 or > 512)
            return GameErrors.ResourceClaimInvalid;
        string floor = input.Floor.ToString(CultureInfo.InvariantCulture);
        if (!WorldSessionEndpoints.IsPlayerNear(doc.UserId, floor, input.TileX, input.TileY, reach))
            return "Hãy lại gần hơn.";
        string location = floor + "#" + input.Visit.ToString(CultureInfo.InvariantCulture);
        string day = doc.GameDay.ToString(CultureInfo.InvariantCulture);
        var claims = db.ResourceClaims.Where(c => c.UserId == doc.UserId && c.Day == day && c.Location == location &&
            c.ItemId == kind);
        if (claims.Any(c => c.TileX == input.TileX && c.TileY == input.TileY)) return GameErrors.ResourceCollected;
        if (claims.Count() >= perVisit) return GameErrors.ResourceClaimInvalid;
        var visitsToday = db.ResourceClaims.Where(c => c.UserId == doc.UserId && c.Day == day &&
            c.Location.Contains("#")).Select(c => c.Location).Distinct().ToList();
        if (!visitsToday.Contains(location) && visitsToday.Count >= MaxMineVisitsPerDay)
            return GameErrors.MineFloorLimit;
        db.ResourceClaims.Add(new ResourceClaim { UserId = doc.UserId, Day = day, Location = location,
            TileX = input.TileX, TileY = input.TileY, ItemId = kind, Amount = 1 });
        return null;
    }

    /// <summary>Everything found goes in the bag, or nothing does (the object stays for later).</summary>
    private static string? GrantMineFinds(StateDocument doc, IItemCatalog items, IReadOnlyList<ArtifactDigResult> finds)
    {
        var granted = new List<ArtifactDigResult>();
        foreach (var find in finds)
        {
            string id = find.ItemId;
            if (id.StartsWith("object_", StringComparison.Ordinal) && !id.Contains('@') &&
                int.TryParse(id.AsSpan(7), NumberStyles.None, CultureInfo.InvariantCulture, out int index) &&
                items.TryGetObject(index, out var named)) id = named.Id;
            if (!items.TryGet(id, out _)) continue;
            string? error = GrantEventItem(doc, items, id, find.Amount);
            if (error != null) return error;
            granted.Add(new ArtifactDigResult(id, find.Amount));
        }
        doc.MineFinds = granted.ToArray();
        return null;
    }

    /// <summary>MineShaft.getMineArea: 0 / 10 above floor 40, 40 to 79, 80 to 120, 121 the Skull Cavern.</summary>
    private static int MineArea(int floor) => floor == 77377 ? 77377 : floor > 120 ? 121 :
        floor >= 80 ? 80 : floor >= 40 ? 40 : floor is > 10 and < 30 ? 10 : 0;

    /// <summary>
    /// BreakableContainer.releaseContents (no Shrine of Challenge): the barrel of the area (118, frost 120,
    /// dark 122, desert 124) rolls Random(x + y * 10000 + daysPlayed); a fifth are empty. Game1.random's
    /// rolls (the soil or sap of a farmer who never reached the bottom) use <paramref name="gameRandom"/>.
    /// </summary>
    public static List<ArtifactDigResult> BarrelContents(int floor, int x, int y, int day, bool reachedBottom,
        Random gameRandom)
    {
        var finds = new List<ArtifactDigResult>();
        void Drop(int index, int amount) => finds.Add(new ArtifactDigResult("object_" + index, amount));
        var random = new Random(unchecked(x + y * 10000 + day));
        int type = MineArea(floor) switch { 40 => 120, 80 => 122, 121 => 124, _ => 118 };
        if (random.NextDouble() < 0.2) return finds;
        if (type is 118 or 120)
        {
            bool frost = type == 120;
            if (random.NextDouble() < 0.65)
            {
                if (random.NextDouble() < 0.8)
                {
                    switch (random.Next(9))
                    {
                        case 0: Drop(382, random.Next(1, 3)); break;
                        case 1: Drop(frost ? 380 : 378, random.Next(1, 4)); break;
                        case 2: break;
                        case 3: Drop(frost ? 378 : 390, random.Next(2, 6)); break;
                        case 4: Drop(388, random.Next(2, frost ? 6 : 3)); break;
                        case 5:
                            Drop(reachedBottom ? (frost ? 84 : 80) : gameRandom.NextDouble() < 0.5 ? 92 : frost ? 371 : 370,
                                random.Next(2, 4));
                            break;
                        case 6: Drop(frost ? 390 : 388, random.Next(2, frost ? 4 : 6)); break;
                        case 7: Drop(390, random.Next(2, 6)); break;
                        case 8: Drop(770, 1); break;
                    }
                }
                else
                {
                    int pick = random.Next(4);
                    Drop(pick == 3 && !frost ? 535 : pick == 1 && frost ? 536 : 78, random.Next(1, 3));
                }
            }
            else if (random.NextDouble() < 0.4)
            {
                switch (random.Next(5))
                {
                    case 0: Drop(frost ? 62 : 66, 1); break;
                    case 1: Drop(frost ? 70 : 68, 1); break;
                    case 2: Drop(709, frost ? random.Next(1, 4) : 1); break;
                    case 3: Drop(frost ? 536 : 535, 1); break;
                    case 4: finds.Add(new ArtifactDigResult(SpecialMineItem(floor, x, y, day), 1)); break;
                }
            }
            return finds;
        }
        // 122 (the dark floors) and 124 (the Skull Cavern).
        if (random.NextDouble() < 0.65)
        {
            if (random.NextDouble() < 0.8)
            {
                switch (random.Next(8))
                {
                    case 0: Drop(382, random.Next(1, 3)); break;
                    case 1: Drop(384, random.Next(1, 4)); break;
                    case 2: break;
                    case 3: Drop(380, random.Next(2, 6)); break;
                    case 4: Drop(378, random.Next(2, 6)); break;
                    case 5: Drop(390, random.Next(2, 6)); break;
                    case 6: Drop(388, random.Next(2, 6)); break;
                    case 7: Drop(881, random.Next(2, 6)); break;
                }
            }
            else
            {
                int pick = random.Next(4);
                Drop(pick == 1 ? 537 : pick == 2 && reachedBottom ? 82 : 78, random.Next(1, 3));
            }
        }
        else if (random.NextDouble() < 0.4)
        {
            switch (random.Next(6))
            {
                case 0: Drop(60, 1); break;
                case 1: Drop(64, 1); break;
                case 2: Drop(709, random.Next(1, 4)); break;
                case 3: Drop(749, 1); break;
                case 4: finds.Add(new ArtifactDigResult(SpecialMineItem(floor, x, y, day), 1)); break;
                case 5: Drop(688, 1); break;
            }
        }
        return finds;
    }

    /// <summary>MineShaft.getSpecialItemForThisMineLevel: Random(level + daysPlayed + x + y * 10000).</summary>
    public static string SpecialMineItem(int level, int x, int y, int day)
    {
        var random = new Random(unchecked(level + day + x + y * 10000));
        string[] choices = level switch
        {
            < 20 => ["weapon_16", "weapon_24", "boot_504", "boot_505", "ring_516", "ring_518"],
            < 40 => ["weapon_22", "weapon_24", "boot_504", "boot_505", "ring_516", "ring_518", "weapon_15"],
            < 60 => ["weapon_6", "weapon_26", "weapon_15", "boot_510", "ring_517", "ring_519", "weapon_27"],
            < 80 => ["weapon_26", "weapon_27", "boot_508", "boot_510", "ring_517", "ring_519", "weapon_19"],
            < 100 => ["weapon_48", "weapon_48", "boot_511", "boot_513", "weapon_18", "weapon_28", "weapon_52"],
            < 120 => ["weapon_19", "weapon_50", "boot_511", "boot_513", "weapon_18", "weapon_46", "ring_887"],
            _ => ["weapon_45", "weapon_50", "boot_511", "boot_513", "weapon_18", "weapon_28", "weapon_52",
                "object_787", "boot_878", "object_856", "ring_859", "ring_887"]
        };
        string pick = choices[random.Next(choices.Length)];
        // Rings are objects in the item catalog ("object_516"), not a "ring_" kind of their own.
        return pick.StartsWith("ring_", StringComparison.Ordinal) ? "object_" + pick[5..] : pick;
    }

    /// <summary>
    /// MineShaft.checkForBuriedItem (Game1.random): 85% nothing; then 7% a rare find (artifacts 96, a lost
    /// book or Mixed Seeds, 110, 112, 585; the area's artifact; Ancient Seed / Prehistoric Tool parts
    /// 126 / 127), 19% Stone or the floor's ore, else 8% nothing, 45% Clay, 12% a geode (a quarter Omni),
    /// otherwise a Cave Carrot (78).
    /// </summary>
    public static List<ArtifactDigResult> BuriedMineItem(int floor, bool lostBookMail, int lostBooksFound, Random random)
    {
        var finds = new List<ArtifactDigResult>();
        if (floor == 77377 || random.NextDouble() >= 0.15) return finds;
        int area = MineArea(floor);
        int index = 330;
        if (random.NextDouble() < 0.07)
        {
            if (random.NextDouble() < 0.75)
            {
                index = random.Next(5) switch
                {
                    0 => 96,
                    1 => lostBookMail ? (lostBooksFound < LostBooks ? 102 : 770) : 770,
                    2 => 110,
                    3 => 112,
                    _ => 585
                };
            }
            else if (random.NextDouble() < 0.75)
            {
                index = area switch
                {
                    0 or 10 => random.NextDouble() < 0.5 ? 121 : 97,
                    40 => random.NextDouble() < 0.5 ? 122 : 336,
                    80 => 99,
                    _ => 330
                };
            }
            else index = random.NextDouble() < 0.5 ? 126 : 127;
        }
        else if (random.NextDouble() < 0.19)
            index = random.NextDouble() < 0.5 ? 390 : MineOreIndex(floor, random);
        else
        {
            if (random.NextDouble() < 0.08) return finds; // createRadialDebris(8): only dirt flies
            if (random.NextDouble() < 0.45) index = 330;
            else if (random.NextDouble() < 0.12)
                index = random.NextDouble() < 0.25 ? 749 : area switch { 0 or 10 => 535, 40 => 536, 80 => 537, _ => 330 };
            else index = 78;
        }
        finds.Add(new ArtifactDigResult(index == 102 ? LostBookId : "object_" + index, 1));
        return finds;
    }

    /// <summary>MineShaft.getOreIndexForLevel.</summary>
    private static int MineOreIndex(int floor, Random random)
    {
        if (floor == 77377) return 380;
        if (floor < 40) return floor >= 20 && random.NextDouble() < 0.1 ? 380 : 378;
        if (floor < 80) return floor >= 60 && random.NextDouble() < 0.1 ? 384 : random.NextDouble() >= 0.75 ? 378 : 380;
        if (floor < 120) return random.NextDouble() < 0.75 ? 384 : random.NextDouble() >= 0.75 ? 378 : 380;
        if (random.NextDouble() < 0.01 + (floor - 120) / 2000d) return 386;
        return random.NextDouble() < 0.75 ? 384 : random.NextDouble() >= 0.75 ? 378 : 380;
    }

    /// <summary>
    /// What may lie on a floor: getRandomItemForThisLevel (Quartz 80; 422 past floor 80; 420 past 20 off the
    /// frozen floors; the area's mineral 86 / 84 / 82, any of them in the Skull Cavern) and the mushroom
    /// floors' 420 / 422 (floors 80-119).
    /// </summary>
    public static HashSet<string> MineFloorItems(int floor)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (!(floor is > 1 and <= 120 || IsSkullCavernFloor(floor) || floor == 77377)) return ids;
        int area = MineArea(floor);
        ids.Add("object_80");
        if (floor > 80) ids.Add("object_422");
        if (floor > 20 && area != 40) ids.Add("object_420");
        switch (area)
        {
            case 0 or 10: ids.Add("object_86"); break;
            case 40: ids.Add("object_84"); break;
            case 80: ids.Add("object_82"); ids.Add("object_420"); ids.Add("object_422"); break;
            case 121: ids.Add("object_86"); ids.Add("object_84"); ids.Add("object_82"); break;
        }
        return ids;
    }
}

/// <summary>A barrel broken or a mine tile hoed at (<paramref name="TileX"/>, <paramref name="TileY"/>) on a floor visit.</summary>
public sealed record MineObjectRequest(Guid RequestId, int Floor, int Visit, int TileX, int TileY, bool Platform = false);
/// <summary>The platform barrels laid on a floor's first visit.</summary>
public sealed record MinePlatformsRequest(Guid RequestId, int Floor, int Count);
/// <summary>The barrels left on a floor's platforms.</summary>
public sealed record MinePlatformCount(int Floor, int Left);
/// <summary>A mineral or mushroom picked up from a mine floor.</summary>
public sealed record MineForageRequest(Guid RequestId, int Floor, int Visit, int TileX, int TileY, string? ItemId);
