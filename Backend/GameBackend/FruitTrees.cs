/// <summary>
/// Fruit trees (TerrainFeatures/FruitTree): saplings planted on the Farm or anywhere in the
/// Greenhouse, 28 days to mature, then one fruit a day in season (every day in the Greenhouse),
/// at most three, better quality every year after maturity. Shaken for the fruit, felled with an axe.
/// Tiles are map tiles (x right, y down), as in the original.
/// </summary>
public sealed record FruitTreeState(string Location, int X, int Y, int Sapling, int DaysUntilMature = 28,
    int GrowthStage = 0, int FruitsOnTree = 0, float Health = 10f, bool Stump = false, bool Flipped = false,
    bool GreenHouseTileTree = false, int LightningDays = 0);

/// <summary>
/// Debris lying around a fruit tree (fruit, coal, wood, sap) that did not fit in the bag: it stays on
/// the ground for the farmer to pick up until the night clears it, as dropped items in the original.
/// </summary>
/// <param name="Held">How many of them had been in the bag before (Item.HasBeenInInventory).</param>
public sealed record FruitTreeDrop(string Location, int X, int Y, string ItemId, int Amount, int Held = 0);
/// <summary>FruitTree.dayUpdate's blocked-growth message for the morning of <paramref name="Day"/>.</summary>
public sealed record FruitTreeWarning(int Day, string Fruit);

public sealed record FruitTreeRequest(Guid RequestId, string? Location, int X, int Y, string? ItemId = null,
    string? Tool = null);

public static partial class GameStateEndpoints
{
    public const int FruitTreeDaysUntilMaturity = 28;

    /// <summary>Data/fruitTrees (1.5): sapling → tree row, season, fruit.</summary>
    internal sealed record FruitTreeKind(string SaplingId, int Row, int Season, string Fruit);

    internal static readonly Dictionary<int, FruitTreeKind> FruitTreeKinds = new()
    {
        [628] = new("cherry_sapling", 0, 0, "object_638"),
        [629] = new("apricot_sapling", 1, 0, "object_634"),
        [630] = new("orange_sapling", 2, 1, "object_635"),
        [631] = new("peach_sapling", 3, 1, "object_636"),
        [632] = new("pomegranate_sapling", 4, 2, "object_637"),
        [633] = new("apple_sapling", 5, 2, "object_613"),
    };

    // Greenhouse.tbin, Back layer without a Buildings tile: S = Type Stone (the floor around the
    // beds, GreenHouseTileTree), D = Diggable bed. The wooden bed border (W) takes no tree.
    private static readonly string[] GreenhouseTreeTiles =
    {
        "....................", "....................", "....................", "....................",
        "....................", "....................", "....................", "......SS...SSS......",
        "..SSSSSSSSSSSSSSSS..", "..S..............SS.", ".SS.DDDDDDDDDDDD.SS.", ".SS.DDDDDDDDDDDD.SS.",
        ".SS.DDDDDDDDDDDD.SS.", ".SS.DDDDDDDDDDDD.SS.", ".SS.DDDDDDDDDDDD.SS.", ".SS.DDDDDDDDDDDD.SS.",
        ".SS.DDDDDDDDDDDD.SS.", ".SS.DDDDDDDDDDDD.SS.", ".SS.DDDDDDDDDDDD.SS.", ".SS.DDDDDDDDDDDD.SS.",
        ".SS..............SS.", "..SSSSSSSSSSSSSSSS..", ".....SSSSSSSSSSS....",
    };

    private static char GreenhouseTreeTile(int x, int y) =>
        y >= 0 && y < GreenhouseTreeTiles.Length && x >= 0 && x < GreenhouseTreeTiles[y].Length
            ? GreenhouseTreeTiles[y][x] : '.';

    private static int? SaplingIndex(string? itemId) =>
        FruitTreeKinds.FirstOrDefault(pair => pair.Value.SaplingId == itemId).Value is { } kind
            ? FruitTreeKinds.First(pair => pair.Value == kind).Key : null;

    private static FruitTreeState? FruitTreeAt(StateDocument doc, string location, int x, int y) =>
        doc.Progress.FruitTrees.FirstOrDefault(tree => tree.Location == location && tree.X == x && tree.Y == y);

    /// <summary>Stored crop/soil tile of a map tile (farm API rows sit one above the map row).</summary>
    private static (int X, int Y) StoredCropTile(string location, int x, int y) =>
        StoredTile(location, x, y - 1);

    /// <summary>
    /// GameLocation.isTileOccupied as the fruit tree sees it: placed objects (floors too), chests,
    /// buildings, other trees and crops. Tilled soil without a crop does not count (IsGrowthBlocked).
    /// </summary>
    private static bool FruitTreeTileOccupied(GameDb db, StateDocument doc, string location, int x, int y,
        FruitTreeState? self)
    {
        if (doc.Progress.FruitTrees.Any(tree => tree != self && tree.Location == location && tree.X == x && tree.Y == y))
            return true;
        if (doc.Progress.PlacedObjects.Any(item => item.Location == location && item.X == x && item.Y == y)) return true;
        if (doc.Chests.Any(chest => chest.Location == location && chest.TileX == x && chest.TileY + 1 == y)) return true;
        var stored = StoredCropTile(location, x, y);
        if (IsFarmland(location) && InBuiltRanchPlot(doc, stored.X, stored.Y)) return true;
        // Weeds, stones and twigs (objects), grass and wild trees (terrain features) and the
        // meteorite (a resource clump) all occupy their tile.
        if (location == "Farm" && doc.Progress.FarmDebris.Any(debris => debris.X == x && debris.Y == y ||
                debris.Kind == "meteorite" && x - debris.X is 0 or 1 && y - debris.Y is 0 or 1)) return true;
        return db.FarmCropStates.Any(crop => crop.UserId == doc.UserId && crop.TileX == stored.X && crop.TileY == stored.Y);
    }

    /// <summary>FruitTree.IsGrowthBlocked: any of the eight surrounding tiles is occupied.</summary>
    private static bool FruitTreeGrowthBlocked(GameDb db, StateDocument doc, string location, int x, int y,
        FruitTreeState? self)
    {
        for (int dx = -1; dx <= 1; dx++)
        for (int dy = -1; dy <= 1; dy++)
            if ((dx != 0 || dy != 0) && FruitTreeTileOccupied(db, doc, location, x + dx, y + dy, self))
                return true;
        return false;
    }

    /// <summary>FruitTree.shake: Silver after a year mature, Gold after two, Iridium after three.</summary>
    public static int FruitQuality(FruitTreeState tree) =>
        tree.DaysUntilMature <= -336 ? 4 : tree.DaysUntilMature <= -224 ? 2 : tree.DaysUntilMature <= -112 ? 1 : 0;

    private static int GrowthStageFor(int daysUntilMature) =>
        daysUntilMature <= 0 ? 4 : daysUntilMature <= 7 ? 3 : daysUntilMature <= 14 ? 2 : daysUntilMature <= 21 ? 1 : 0;

    private static bool FruitInSeason(FruitTreeState tree, int day) =>
        tree.Location == GreenhouseSoil.Location ||
        FruitTreeKinds.TryGetValue(tree.Sapling, out var kind) && Season(day) == kind.Season;

    /// <summary>The morning of a new day: FruitTree.seasonUpdate then FruitTree.dayUpdate for every tree.</summary>
    private static void FruitTreeMorning(GameDb db, StateDocument doc, int endedDay, int day, int bedTime = 0)
    {
        // Debris left on the ground is gone by the morning.
        doc.Progress.FruitTreeDrops.Clear();
        StrikeFruitTrees(db, doc, endedDay, BedClock(bedTime));
        doc.Progress.FruitTreeWarning = null;
        var trees = doc.Progress.FruitTrees;
        bool seasonChanged = Season(endedDay) != Season(day);
        for (int i = 0; i < trees.Count; i++)
        {
            var tree = trees[i];
            if (seasonChanged && !FruitInSeason(tree, day)) tree = tree with { FruitsOnTree = 0 };
            // FruitTree.dayUpdate: the lightning countdown runs out, and its coal goes with it.
            if (tree.LightningDays > 0)
            {
                tree = tree with { LightningDays = tree.LightningDays - 1 };
                if (tree.LightningDays <= 0) tree = tree with { FruitsOnTree = 0 };
            }
            bool blocked = FruitTreeGrowthBlocked(db, doc, tree.Location, tree.X, tree.Y, trees[i]);
            if (!blocked || tree.DaysUntilMature <= 0)
            {
                int days = Math.Min(tree.DaysUntilMature, FruitTreeDaysUntilMaturity) - 1;
                tree = tree with { DaysUntilMature = days, GrowthStage = GrowthStageFor(days) };
            }
            // "UI:FruitTree_Warning", a global message shown only while no other is up: the first
            // blocked tree that is not grown yet names its fruit that morning.
            else if (tree.GrowthStage != 4 && doc.Progress.FruitTreeWarning == null &&
                     FruitTreeKinds.TryGetValue(tree.Sapling, out var blockedKind))
                doc.Progress.FruitTreeWarning = new FruitTreeWarning(day, blockedKind.Fruit);
            // A struck tree bears coal in any season but winter.
            if (!tree.Stump && tree.GrowthStage == 4 &&
                (tree.LightningDays > 0 && Season(day) != 3 || FruitInSeason(tree, day)))
                tree = tree with { FruitsOnTree = Math.Min(3, tree.FruitsOnTree + 1) };
            if (tree.Stump) tree = tree with { FruitsOnTree = 0 };
            trees[i] = tree;
        }
    }

    /// <summary>
    /// Utility.performLightningUpdate on a stormy day, every ten minutes until midnight or bedtime, then once for
    /// every hour left until 23:00 (Utility.overnightLightning): a 12.5% roll
    /// for a strike, then (lightning rods aside) a 25% roll that it hits a random terrain feature on
    /// the Farm. A fruit tree hit is shaken and struck (struckByLightningCountdown = 4): it bears
    /// coal for four days. Only fruit trees and tilled soil are known to the server, so the target is
    /// picked among those; a living crop hit is killed (HoeDirt.performToolAction(null, 50) -> Crop.Kill).
    /// </summary>
    private static void StrikeFruitTrees(GameDb db, StateDocument doc, int day, int bedTime)
    {
        if (WeatherOnDay(doc.UserId, day) != DailyEvents.FarmWeather.Storm) return;
        var trees = doc.Progress.FruitTrees;
        var farmTrees = Enumerable.Range(0, trees.Count).Where(i => trees[i].Location == "Farm").ToList();
        // Lightning rods and crops (machines-a): see MachinesA.cs.
        var hoeDirt = LightningHoeDirt(db, doc);
        double luck = LuckOf(doc, day);
        var strikes = new List<(int Time, bool Overnight)>();
        for (int time = 610; time < 2400 && time <= bedTime; time += time % 100 == 50 ? 50 : 10) strikes.Add((time, false));
        for (int hour = 1; hour <= (2300 - bedTime) / 100; hour++) strikes.Add((bedTime + hour * 100, true));
        // CalculateMinutesUntilMorning(timeOfDay) is read off the bedtime clock: a battery charged overnight still has that
        // long to go when the new day starts.
        long byDay = MachineRules.ReadyAtMorning(day, 1);
        long overnight = MachineRules.ReadyAt(day + 1, MachineRules.DayStart, MinutesToMorning(bedTime));
        foreach (var (time, late) in strikes)
        {
            var random = new Random(StrikeSeed(doc.UserId, day, time));
            if (random.NextDouble() >= 0.125 + luck) continue;
            if (TryChargeLightningRod(doc, late ? overnight : byDay, random)) continue;
            if (random.NextDouble() >= 0.25 - luck) continue;
            int pick = random.Next(Math.Max(1, farmTrees.Count + hoeDirt.Count));
            if (pick >= farmTrees.Count)
            {
                if (pick - farmTrees.Count < hoeDirt.Count) StrikeHoeDirt(db, doc, hoeDirt[pick - farmTrees.Count]);
                continue;
            }
            int index = farmTrees[pick];
            trees[index] = trees[index] with { LightningDays = 4, FruitsOnTree = 0 };
        }
    }

    /// <summary>What a tree drops: coal while struck by lightning, else its fruit at the tree's quality.</summary>
    private static string? FruitDropId(FruitTreeState tree) =>
        tree.LightningDays > 0 ? "coal"
        : FruitTreeKinds.TryGetValue(tree.Sapling, out var kind) ? WithQuality(kind.Fruit, FruitQuality(tree)) : null;

    private static void DropFruit(StateDocument doc, IItemCatalog catalog, string location, FruitTreeState tree, int amount)
    {
        if (FruitDropId(tree) is not string fruit) return;
        GiveOrDrop(doc, catalog, location, tree.X, tree.Y, fruit, amount);
        CountHomeGrown(doc, fruit, amount);
    }

    /// <summary>Into the bag what fits; the rest falls on the ground by the tree (Debris).</summary>
    private static void GiveOrDrop(StateDocument doc, IItemCatalog catalog, string location, int x, int y,
        string id, int amount)
    {
        if (amount <= 0) return;
        int given = 0;
        if (catalog.TryGet(id, out var item))
            while (given < amount && CanAdd(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize))
            {
                Add(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize);
                given++;
            }
        Drop(doc, location, x, y, id, amount - given);
    }

    private static void Drop(StateDocument doc, string location, int x, int y, string id, int amount, int held = 0)
    {
        if (amount <= 0) return;
        var drops = doc.Progress.FruitTreeDrops;
        int index = drops.FindIndex(drop => drop.Location == location && drop.X == x && drop.Y == y && drop.ItemId == id);
        if (index >= 0) drops[index] = drops[index] with { Amount = drops[index].Amount + amount, Held = drops[index].Held + held };
        else drops.Add(new FruitTreeDrop(location, x, y, id, amount, held));
    }

    /// <summary>Picking up the items lying by a tree: what fits goes in the bag, the rest stays.</summary>
    private static string? PickUpFruitTreeDrops(StateDocument doc, FruitTreeRequest input, IItemCatalog catalog)
    {
        string location = input.Location ?? "";
        string? away = FruitTreeReach(doc, location, input.X, input.Y);
        if (away != null) return away;
        var drops = doc.Progress.FruitTreeDrops;
        bool any = false, full = false;
        for (int i = drops.Count - 1; i >= 0; i--)
        {
            var drop = drops[i];
            if (drop.Location != location || drop.X != input.X || drop.Y != input.Y) continue;
            if (!catalog.TryGet(drop.ItemId, out var item)) { drops.RemoveAt(i); continue; }
            int given = 0;
            while (given < drop.Amount && CanAdd(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize))
            {
                Add(doc.Inventory, item.Id, 1, item.MaxStack, doc.BagSize);
                given++;
            }
            any |= given > 0;
            full |= given < drop.Amount;
            if (given >= drop.Amount) drops.RemoveAt(i);
            else drops[i] = drop with { Amount = drop.Amount - given, Held = Math.Max(0, drop.Held - given) };
        }
        return !any && full ? "Túi đồ đã đầy." : null;
    }

    /// <summary>
    /// GameLocation.explode: every fruit tree inside the blast square takes
    /// FruitTree.performToolAction(null, radius / 2). A mature tree is shaken (its fruit falls) and
    /// loses that much health, falling or breaking like an axe would; a tree at stage 3 loses health
    /// and breaks into 20-30 wood; younger ones are simply destroyed. Everything lands on the ground.
    /// </summary>
    private static void ExplodeFruitTrees(StateDocument doc, string location, int x, int y, int radius)
    {
        int explosion = radius / 2;
        if (explosion <= 0) return;
        var trees = doc.Progress.FruitTrees;
        bool forester = doc.Progress.Professions.Contains(12);
        for (int i = trees.Count - 1; i >= 0; i--)
        {
            var tree = trees[i];
            if (tree.Location != location || Math.Abs(tree.X - x) > radius || Math.Abs(tree.Y - y) > radius) continue;
            if (tree.GrowthStage >= 4)
            {
                if (!tree.Stump && tree.FruitsOnTree > 0 && FruitDropId(tree) is string fruit)
                    Drop(doc, location, tree.X, tree.Y, fruit, tree.FruitsOnTree);
                var next = tree with { FruitsOnTree = 0, Health = tree.Health - explosion };
                if (next.Health > 0) { trees[i] = next; continue; }
                if (!tree.Stump)
                {
                    Drop(doc, location, tree.X, tree.Y, "wood", (int)((forester ? 1.25 : 1.0) * 12));
                    Drop(doc, location, tree.X, tree.Y, "object_92", 10);
                    trees[i] = next with { Stump = true, Health = 5f };
                }
                else
                {
                    Drop(doc, location, tree.X, tree.Y, "wood", (int)((forester ? 1.25 : 1.0) * 5));
                    Drop(doc, location, tree.X, tree.Y, "object_92", 1);
                    trees.RemoveAt(i);
                }
            }
            else if (tree.GrowthStage >= 3)
            {
                float health = tree.Health - explosion;
                if (health > 0) { trees[i] = tree with { Health = health }; continue; }
                // createRadialDebris(12, 20-30, resource: false): flying chips only, no wood.
                trees.RemoveAt(i);
            }
            else trees.RemoveAt(i);
        }
    }

    private static bool FruitTreeMap(string? location) => IsFarmland(location) || location == GreenhouseSoil.Location;

    private static string? FruitTreeReach(StateDocument doc, string location, int x, int y) =>
        WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, location, x + 0.5f, 0.5f - y, 2.5f)
            ? null : "Hãy lại gần cây ăn quả.";

    private static void MapFruitTrees(WebApplication app)
    {
        app.MapPost("/api/game/fruit-trees/plant", async (HttpRequest request, FruitTreeRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => PlantFruitTree(db, doc, input)));
        app.MapPost("/api/game/fruit-trees/shake", async (HttpRequest request, FruitTreeRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => ShakeFruitTree(doc, input, catalog)));
        app.MapPost("/api/game/fruit-trees/chop", async (HttpRequest request, FruitTreeRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => ChopFruitTree(doc, input, catalog)));
        app.MapPost("/api/game/fruit-trees/pickup", async (HttpRequest request, FruitTreeRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => PickUpFruitTreeDrops(doc, input, catalog)));
    }

    /// <summary>Object.placementAction for a sapling (Object.cs: isSapling).</summary>
    private static string? PlantFruitTree(GameDb db, StateDocument doc, FruitTreeRequest input)
    {
        string location = input.Location ?? "";
        int x = input.X, y = input.Y;
        if (!FruitTreeMap(location)) return "Chỉ trồng được cây ăn quả trên nông trại hoặc trong nhà kính.";
        if (SaplingIndex(input.ItemId) is not int sapling) return "Đây không phải cây giống ăn quả.";
        if (x is < 0 or > 200 || y is < 0 or > 200) return "Ô không hợp lệ.";
        bool greenhouse = location == GreenhouseSoil.Location;
        char ground = greenhouse ? GreenhouseTreeTile(x, y) : '.';
        if (greenhouse)
        {
            if (!doc.Progress.Milestones.RewardArrived("pantry", doc.GameDay)) return "Nhà kính chưa được sửa.";
            if (ground == '.') return "Không thể trồng cây ở đây.";
        }
        string? away = FruitTreeReach(doc, location, x, y);
        if (away != null) return away;
        // Object.canBePlacedHere: a sapling never goes on tilled soil.
        var stored = StoredCropTile(location, x, y);
        if (LandSlots.SlotOf(location) is > 0 and int slot)
        {
            if (LandAt(doc, slot) == null) return NotYourLand;
            if (LandGround(doc, stored.X, stored.Y + 1) != LandCatalog.Soil) return "Không thể trồng cây ở đây.";
        }
        if (doc.Progress.FarmSoil.ContainsKey(FarmTileKey(stored.X, stored.Y)) ||
            doc.Progress.ArtifactSpots.Contains(new ArtifactSpot(location, x, y)) ||
            FruitTreeTileOccupied(db, doc, location, x, y, null))
            return "Không thể trồng cây ở đây.";
        // Object.placementAction: no tree within two tiles (Object.cs.13060)...
        if (doc.Progress.FruitTrees.Any(tree => tree.Location == location &&
                Math.Abs(tree.X - x) <= 2 && Math.Abs(tree.Y - y) <= 2))
            return "Quá gần một cây khác.";
        // ...and room to grow on all eight sides (UI:FruitTree_PlacementWarning).
        if (FruitTreeGrowthBlocked(db, doc, location, x, y, null))
            return "Cây giống cần các ô xung quanh trống để lớn.";
        if (!TakeItems(doc.Inventory, input.ItemId!, 1)) return "Bạn không còn cây giống này.";
        doc.Progress.FruitTrees.Add(new FruitTreeState(location, x, y, sapling,
            Flipped: new Random(HashCode.Combine(doc.UserId, doc.GameDay, x, y)).NextDouble() < 0.5,
            GreenHouseTileTree: ground == 'S'));
        return null;
    }

    /// <summary>FruitTree.shake from performUseAction: every fruit on a mature tree drops to the farmer.</summary>
    private static string? ShakeFruitTree(StateDocument doc, FruitTreeRequest input, IItemCatalog catalog)
    {
        string location = input.Location ?? "";
        var tree = FruitTreeAt(doc, location, input.X, input.Y);
        if (tree == null) return "Không có cây ở đây.";
        string? away = FruitTreeReach(doc, location, input.X, input.Y);
        if (away != null) return away;
        if (tree.Stump || tree.GrowthStage < 4 || tree.FruitsOnTree <= 0) return null;
        // Every fruit falls: into the bag, or on the ground when the bag is full.
        DropFruit(doc, catalog, location, tree, tree.FruitsOnTree);
        Replace(doc, tree, tree with { FruitsOnTree = 0 });
        return null;
    }

    private static void Replace(StateDocument doc, FruitTreeState old, FruitTreeState? now)
    {
        int index = doc.Progress.FruitTrees.IndexOf(old);
        if (index < 0) return;
        if (now == null) doc.Progress.FruitTrees.RemoveAt(index);
        else doc.Progress.FruitTrees[index] = now;
    }

    private static bool GiveAll(StateDocument doc, IItemCatalog catalog, params (string Id, int Amount)[] items)
    {
        var resolved = new List<(string Id, int Amount, int Max)>();
        foreach (var (id, amount) in items)
        {
            if (amount <= 0) continue;
            if (!catalog.TryGet(id, out var item)) return false;
            resolved.Add((item.Id, amount, item.MaxStack));
        }
        var copy = doc.Inventory.Select(stack => new StackEntry { Slot = stack.Slot, ItemId = stack.ItemId, Amount = stack.Amount }).ToList();
        foreach (var (id, amount, max) in resolved)
        {
            if (!CanAdd(copy, id, amount, max, doc.BagSize)) return false;
            Add(copy, id, amount, max, doc.BagSize);
        }
        foreach (var (id, amount, max) in resolved) Add(doc.Inventory, id, amount, max, doc.BagSize);
        return true;
    }

    /// <summary>FruitTree.performToolAction for the Axe (and the Pickaxe/Hoe on a young tree).</summary>
    private static string? ChopFruitTree(StateDocument doc, FruitTreeRequest input, IItemCatalog catalog)
    {
        string location = input.Location ?? "";
        var tree = FruitTreeAt(doc, location, input.X, input.Y);
        if (tree == null) return "Không có cây ở đây.";
        string? away = FruitTreeReach(doc, location, input.X, input.Y);
        if (away != null) return away;
        string tool = input.Tool ?? "axe";
        int tier = tool switch
        {
            "axe" => ToolTier(doc, "axe", "Axe"),
            "pickaxe" => ToolTier(doc, "pickaxe", "Pickaxe"),
            "hoe" => ToolTier(doc, "hoe", "Hoe"),
            _ => -1
        };
        if (tier < 0) return "Bạn không mang dụng cụ phù hợp.";
        bool axe = tool == "axe";
        var random = new Random(HashCode.Combine(doc.UserId, doc.GameDay, input.X, input.Y, tree.Health));
        int foraging = GameProgression.LevelFromExperience(doc.SkillExperience[2]);
        bool forester = doc.Progress.Professions.Contains(12);

        if (tree.GrowthStage >= 4)
        {
            if (!axe) return "Hãy dùng rìu để chặt cây.";
            // The Debris(12, Random(upgradeLevel * 2, upgradeLevel * 4), ..., groundLevel, color) of
            // every chop is a CHUNKS debris: wood chips that vanish, nothing to pick up.
            int chips = 0;
            int fruits = tree.Stump ? 0 : tree.FruitsOnTree;
            float damage = tier switch { 0 => 1f, 1 => 1.25f, 2 => 1.67f, 3 => 2.5f, _ => 5f };
            float health = tree.Health - damage;
            var next = tree with { Health = health };
            int wood = chips, sap = 0;
            bool removed = false;
            if (health <= 0)
            {
                if (!tree.Stump)
                {
                    // The tree falls: 12 wood (Forester +25%) and 10 sap where it lands.
                    next = next with { Stump = true, Health = 5f, FruitsOnTree = 0 };
                    wood += (int)((forester ? 1.25 : 1.0) * 12);
                    sap += 10;
                }
                else
                {
                    // The stump breaks: 5 wood (Forester +25%) and 1 sap.
                    wood += (int)((forester ? 1.25 : 1.0) * 5);
                    sap += 1;
                    removed = true;
                }
            }
            if (fruits > 0)
            {
                // The fruit on the tree drops with the first chop.
                DropFruit(doc, catalog, location, tree, fruits);
                next = next with { FruitsOnTree = 0 };
            }
            GiveOrDrop(doc, catalog, location, tree.X, tree.Y, "wood", wood);
            GiveOrDrop(doc, catalog, location, tree.X, tree.Y, "object_92", sap);
            Replace(doc, tree, removed ? null : next);
            return null;
        }
        if (tree.GrowthStage >= 3)
        {
            if (!axe) return "Hãy dùng rìu để chặt cây.";
            // The chop's chips are CHUNKS (nothing to pick up); createDebris(12, n) gives n wood,
            // one more while Random < damage * 0.08 + Foraging / 200.
            int wood = 0;
            float damage = tier switch { 0 => 2f, 1 => 2.5f, 2 => 3.34f, 3 => 5f, _ => 10f };
            while (random.NextDouble() < damage * 0.08 + foraging / 200.0) wood++;
            float health = tree.Health - damage;
            // Felled: createRadialDebris(12, 20-30, resource: false) is only flying chips.
            GiveOrDrop(doc, catalog, location, tree.X, tree.Y, "wood", wood);
            Replace(doc, tree, health <= 0 ? null : tree with { Health = health });
            return null;
        }
        // A sprout or sapling is pulled up in one blow; an Axe may give a piece of wood.
        int bonus = axe && tree.GrowthStage >= 1 && random.NextDouble() < foraging / 10.0 ? 1 : 0;
        GiveOrDrop(doc, catalog, location, tree.X, tree.Y, "wood", bonus);
        Replace(doc, tree, null);
        return null;
    }
}
