using System.Globalization;

/// <summary>
/// The clock a machine request counts on. It runs on the client, so the server holds it to what can be true: within the
/// day (6:00 to 26:00), never behind a minute this farmer already used today, and in production no further into the
/// day than the real time since it began allows (Game:BoundMachineClock turns that on elsewhere).
/// </summary>
internal sealed record MachineClock(bool RealTime)
{
    /// <summary>FarmDayClock: 840 real seconds for the 1200 minutes of a day.</summary>
    private const double MinutesPerSecond = 1200.0 / 840.0;
    /// <summary>Room for loading screens and a late request.</summary>
    private const int SlackMinutes = 30;

    internal static MachineClock From(WebApplication app) =>
        new(app.Configuration.GetValue<bool?>("Game:BoundMachineClock") ?? app.Environment.IsProduction());

    /// <summary>The minute to count with, or the claimed one when it is no time of day (the callers refuse that).</summary>
    internal int Minute(PlayerProgress progress, Guid userId, int day, int claimed, GameDb db)
    {
        if (claimed is < MachineRules.DayStart or > MachineRules.DayEnd) return claimed;
        int minute = claimed;
        // A festival puts the clock on to the evening when it ends, and admins can set the time.
        if (RealTime && progress.LastDayAdvancedUtc is DateTime began && began <= DateTime.UtcNow &&
            !GameStateEndpoints.IsFestival(day) && !AdminAccess.IsAdmin(db.Users.Find(userId)))
            minute = (int)Math.Min(minute, MachineRules.DayStart + SlackMinutes +
                (DateTime.UtcNow - began).TotalSeconds * MinutesPerSecond);
        if (progress.MachineClockDay == day) minute = Math.Max(minute, progress.MachineClockMinute);
        progress.MachineClockDay = day;
        progress.MachineClockMinute = minute;
        return minute;
    }
}

/// <summary>
/// Machines and producers (Object.performObjectDropInAction, performDropDownAction, checkForAction,
/// performToolAction, DayUpdate, minutesElapsed). What each takes and makes is in MachineRules.cs, shared with the
/// client. A working machine holds its product in Output and the time it is done in ReadyAt; the time never depends on
/// how the night passed, because a machine day always counts 1600 minutes.
/// </summary>
public static partial class GameStateEndpoints
{
    private const string CaveLocation = "FarmCave";
    /// <summary>A producer whose time does not run: a bee house indoors, a solar panel between sunny mornings.</summary>
    private const long NeverByTime = long.MaxValue;
    /// <summary>performDropDownAction "Solar Panel": 16800 minutes, 2400 off every sunny morning.</summary>
    private const int SolarMinutes = 16800, SolarMorning = 2400;

    internal static bool IsFestival(int day) => EventCalendar.Value.IsFestivalDay(new DailyEvents.FarmDate(day));

    private static int ClockMinute(MachineClock clock, StateDocument doc, int claimed, GameDb db) =>
        clock.Minute(doc.Progress, doc.UserId, doc.GameDay, claimed, db);

    /// <summary>The big craftable index of a placed object, or -1.</summary>
    internal static int MachineIndex(string itemId) =>
        itemId.StartsWith("big_craftable_", StringComparison.Ordinal) &&
        int.TryParse(itemId.AsSpan("big_craftable_".Length), NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            ? index : -1;

    /// <summary>GameLocation.IsOutdoors, of the places objects can stand in.</summary>
    private static bool IsOutdoors(string location) => location == "Farm";

    /// <summary>The bedtime clock (hhmm); a client that sent none went to bed at midnight.</summary>
    private static int BedClock(int bedTime) => bedTime is < 600 or > 2600 ? DefaultBedTime : bedTime;

    /// <summary>Utility.CalculateMinutesUntilMorning(currentTime).</summary>
    private static int MinutesToMorning(int clock) =>
        MachineRules.DayEnd - (clock / 100 * 60 + clock % 100) + MachineRules.NightMinutes;

    private static void Replace(StateDocument doc, PlacedObject old, PlacedObject now)
    {
        int index = doc.Progress.PlacedObjects.IndexOf(old);
        if (index >= 0) doc.Progress.PlacedObjects[index] = now;
    }

    // ── Producers ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// performDropDownAction and what checkForAction starts again after a harvest: the Bee House (4 mornings), Worm Bin
    /// (next morning), Solar Panel and tappers. Anything else stays empty.
    /// </summary>
    private static PlacedObject StartProducing(PlacedObject placed, int day, Random random)
    {
        switch (MachineIndex(placed.ItemId))
        {
            case MachineRules.BeeHouse:
                return placed with
                {
                    Output = HoneyId, OutputCount = 1,
                    // Object.minutesElapsed: "Bee House" && !environment.IsOutdoors returns at once.
                    ReadyAt = IsOutdoors(placed.Location) ? MachineRules.ReadyAtMorning(day, 4) : NeverByTime
                };
            case MachineRules.WormBin:
                return placed with
                {
                    Output = ObjectItemIds.ForIndex(685), OutputCount = random.Next(2, 6),
                    ReadyAt = MachineRules.ReadyAtMorning(day, 1)
                };
            case MachineRules.SolarPanel:
                return placed with
                {
                    Output = BatteryPackId, OutputCount = 1, ReadyAt = NeverByTime,
                    Variant = SolarMinutes.ToString(CultureInfo.InvariantCulture)
                };
            case MachineRules.Tapper or MachineRules.HeavyTapper:
            {
                // Tree.UpdateTapperProduct: Oak Resin 7 days, Maple Syrup 9, Pine Tar 5; a Heavy Tapper half, rounded down.
                var (product, days) = placed.Variant switch { "oak" => (725, 7), "maple" => (724, 9), _ => (726, 5) };
                if (MachineIndex(placed.ItemId) == MachineRules.HeavyTapper) days = Math.Max(1, days / 2);
                return placed with
                {
                    Output = ObjectItemIds.ForIndex(product), OutputCount = 1, ReadyAt = MachineRules.ReadyAtMorning(day, days)
                };
            }
            default:
                return placed with { Output = null, ReadyAt = 0, OutputCount = 1 };
        }
    }

    /// <summary>
    /// Object.DayUpdate. It runs while the clock still shows the bedtime, so a bee house that starts in the first spring
    /// morning is done (1560 - bedtime) + 400 minutes after its fourth night. Products of the daily machines appear at the
    /// first ten minutes (minutesUntilReady 0 or 1), the Coffee Maker's at once.
    /// </summary>
    private static void MachinesMorning(StateDocument doc, int day, int bedTime, bool rainToday)
    {
        bool winter = Season(day) == 3;
        int toMorning = MinutesToMorning(BedClock(bedTime));
        long dawn = MachineRules.ReadyAtMorning(day, 0), firstTick = dawn + 10;
        var random = Random.Shared;
        var placed = doc.Progress.PlacedObjects;
        for (int i = 0; i < placed.Count; i++)
        {
            var item = placed[i];
            PlacedObject Holding(int index, int count, long readyAt) => item with
            {
                Output = ObjectItemIds.ForIndex(index), OutputCount = count,
                // One already waiting stays ready when the new one takes its place.
                ReadyAt = item.Output != null && item.ReadyAt <= dawn ? dawn : readyAt
            };
            placed[i] = MachineIndex(item.ItemId) switch
            {
                MachineRules.BeeHouse when winter => item with { Output = null, ReadyAt = 0, OutputCount = 1 },
                MachineRules.BeeHouse when item.Output == null => item with
                {
                    Output = HoneyId, OutputCount = 1,
                    ReadyAt = IsOutdoors(item.Location)
                        ? MachineRules.ReadyAt(day, MachineRules.DayStart, toMorning + 3 * MachineRules.MachineDay) : NeverByTime
                },
                MachineRules.SolarPanel when item.Output != null && item.ReadyAt == NeverByTime && !rainToday &&
                                             IsOutdoors(item.Location) => SunOn(item, dawn),
                MachineRules.SodaMachine => Holding(167, 1, firstTick),
                MachineRules.CoffeeMaker => Holding(395, 1, dawn),
                MachineRules.EndlessFortune => Holding(FortuneGift(day, random), 1, firstTick),
                MachineRules.StatueOfPerfection => Holding(386, random.Next(2, 9), firstTick),
                MachineRules.TruePerfection => Holding(74, 1, firstTick),
                MachineRules.MushroomBox when item.Output == null => Holding(MushroomRoll(random), 1, firstTick),
                _ => item
            };
        }
    }

    private static PlacedObject SunOn(PlacedObject panel, long dawn)
    {
        int left = int.TryParse(panel.Variant, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) ? minutes : SolarMinutes;
        left -= SolarMorning;
        return left <= 0 ? panel with { ReadyAt = dawn, Variant = null }
            : panel with { Variant = left.ToString(CultureInfo.InvariantCulture) };
    }

    /// <summary>DayUpdate case 127: the favourite gift of today's birthday villager, else a diamond, iridium bar, omni geode or gold bar.</summary>
    private static int FortuneGift(int day, Random random)
    {
        int gift = NpcGiftTastes.BirthdayFavourite(day);
        return gift >= 0 ? gift : random.Next(4) switch { 0 => 72, 1 => 337, 2 => 749, _ => 336 };
    }

    /// <summary>DayUpdate case 128, the farm cave's mushroom boxes.</summary>
    private static int MushroomRoll(Random random) =>
        random.NextDouble() < 0.025 ? 422 : random.NextDouble() < 0.075 ? 281 : random.NextDouble() < 0.09 ? 257 :
        random.NextDouble() < 0.15 ? 420 : 404;

    // ── Loading ──────────────────────────────────────────────────────────────────────────────

    /// <summary>The held stack as MachineRules sees it, or null for what is no Object (tools, weapons, rings, hats).</summary>
    private static MachineInput? MachineInputOf(StateDocument doc, StackEntry held, IItemCatalog catalog)
    {
        int craftable = MachineIndex(held.ItemId);
        int index = craftable >= 0 ? craftable : ShippingRules.IndexOf(held.ItemId);
        if (index < 0) return null;
        int category = 0;
        if (craftable < 0)
        {
            if (!GameObjectData.TryGet(index, out var info) || info.Type == "Ring") return null;
            category = info.Category;
        }
        string baseId = RecipeIngredients.BaseId(held.ItemId);
        int hash = baseId.IndexOf('#');
        return new MachineInput
        {
            Index = index, Category = category, Quality = RecipeIngredients.Quality(held.ItemId), Stack = held.Amount,
            Coal = doc.Inventory.Where(stack => stack.ItemId == "coal").Sum(stack => stack.Amount),
            PreservedFrom = hash > 0 ? ShippingRules.IndexOf(baseId[(hash + 1)..]) : -1,
            BigCraftable = craftable >= 0,
            Deconstructs = DeconstructorOutput(doc, held.ItemId, catalog) != null
        };
    }

    /// <summary>
    /// performObjectDropInAction: the held stack alone must be large enough and pays with its own quality. A busy
    /// machine takes nothing but Fairy Dust; only the Crystalarium changes its gem while it works.
    /// </summary>
    private static string? LoadMachine(StateDocument doc, ObjectActionRequest input, IItemCatalog catalog)
    {
        const string refused = "Máy không nhận vật phẩm này.";
        var placed = FindPlaced(doc, input.ObjectId);
        if (placed == null) return "Không tìm thấy máy.";
        if (!NearObject(doc, placed.Location, placed.X, placed.Y)) return "Hãy lại gần máy.";
        if (!ValidMinute(input.Minute)) return "Thời gian không hợp lệ.";
        var stack = doc.Inventory.Where(item => item.ItemId == input.ItemId && item.Amount > 0)
            .OrderByDescending(item => item.Amount).FirstOrDefault();
        if (stack == null) return "Bạn không còn vật phẩm này.";
        if (MachineInputOf(doc, stack, catalog) is not MachineInput held) return refused;
        int machine = MachineIndex(placed.ItemId);
        bool working = placed.Output != null && GameMinute(doc, input.Minute) < placed.ReadyAt;
        if (held.Index == MachineRules.FairyDust && !held.BigCraftable) return SprinkleFairyDust(doc, placed, stack, working, input.Minute);
        if (!MachineRules.TakesItems(machine)) return refused;
        if (machine == MachineRules.Crystalarium)
        {
            // A finished copy has to be taken first; the gem already being copied is turned away.
            if (placed.Output != null && (!working || ShippingRules.IndexOf(placed.Output) == held.Index)) return refused;
        }
        else if (placed.Output != null || placed.Variant != null) return "Máy đang bận.";

        var refusal = MachineRules.Check(machine, held, out int uses);
        if (refusal != MachineRefusal.None) return MachineRules.Message(refusal) ?? refused;

        (string Id, int Count) product;
        if (machine == MachineRules.GeodeCrusher)
        {
            var (treasure, amount) = GeodeTreasure(doc, held.Index);
            product = (ObjectItemIds.ForIndex(treasure), amount);
        }
        else if (machine == MachineRules.Deconstructor) product = DeconstructorOutput(doc, stack.ItemId, catalog)!.Value;
        else
        {
            var made = MachineRules.Make(machine, held, Random.Shared);
            string id = ObjectItemIds.ForIndex(made.Index);
            if (made.Preserves)
            {
                // Aged Roe names the fish the roe came from, not the roe ("object_447#fish_128").
                string source = RecipeIngredients.BaseId(stack.ItemId);
                if (held.Index == MachineRules.Roe) source = source.Contains('#') ? source[(source.IndexOf('#') + 1)..] : "";
                if (source.Length > 0) id += "#" + source;
            }
            else id = WithQuality(id, made.Quality);
            product = (id, made.Count);
        }
        if (!catalog.TryGet(product.Id, out _)) return refused;
        if (machine == MachineRules.GeodeCrusher) doc.Progress.GeodesCracked++;
        if (MachineRules.BurnsCoal(machine)) BurnCoal(doc);
        stack.Amount -= uses;
        if (stack.Amount <= 0) doc.Inventory.Remove(stack);

        int minutes = MachineRules.Minutes(machine, held);
        if (machine == MachineRules.SlimeIncubator)
        {
            // It keeps the egg like the other incubators: nothing to collect, a slime hatches where slimes can live.
            if (HasProfession(doc, CoopmasterProfession)) minutes /= 2;
            Replace(doc, placed, placed with { Variant = product.Id, ReadyAt = MachineRules.ReadyAt(doc.GameDay, input.Minute, minutes) });
        }
        else
            Replace(doc, placed, placed with
            {
                Output = product.Id, OutputCount = product.Count, ReadyAt = MachineRules.ReadyAt(doc.GameDay, input.Minute, minutes)
            });
        return null;
    }

    /// <summary>Farmer.ConsumeInventoryItem(382, 1): from the last coal stack of the bag.</summary>
    private static void BurnCoal(StateDocument doc)
    {
        var coal = doc.Inventory.Where(stack => stack.ItemId == "coal" && stack.Amount > 0).OrderByDescending(stack => stack.Slot).FirstOrDefault();
        if (coal != null && --coal.Amount == 0) doc.Inventory.Remove(coal);
    }

    /// <summary>
    /// Fairy Dust (872) finishes whatever a machine is doing, except in incubators; in a cask it brings the next quality.
    /// On a Solar Panel only the next sunny morning shows it.
    /// </summary>
    private static string? SprinkleFairyDust(StateDocument doc, PlacedObject placed, StackEntry dust, bool working, int minute)
    {
        if (placed.Output == null || !working || IsIncubator(placed.ItemId)) return "Máy không nhận vật phẩm này.";
        PlacedObject done;
        if (placed.ItemId == CaskId)
        {
            int quality = RecipeIngredients.Quality(placed.Output);
            if (quality >= 4) return "Máy không nhận vật phẩm này.";
            int next = CaskNextQuality(quality);
            done = placed with
            {
                Output = WithQuality(RecipeIngredients.BaseId(placed.Output), next), Variant = CaskDays(CaskDaysForQuality(next)),
                ReadyAt = next == 4 ? MachineRules.ReadyAt(doc.GameDay, minute, 10) : placed.ReadyAt
            };
        }
        else if (MachineIndex(placed.ItemId) == MachineRules.SolarPanel) done = placed with { Variant = "10" };
        else if (placed.ReadyAt == NeverByTime) done = placed;
        else done = placed with { ReadyAt = GameMinute(doc, minute) };
        if (--dust.Amount <= 0) doc.Inventory.Remove(dust);
        Replace(doc, placed, done);
        return null;
    }

    // Data/CraftingRecipes by output ("big_craftable_12", "object_710"): ingredients as written and whether one comes out.
    private static readonly Lazy<Dictionary<string, (string[] Ingredients, bool Single)>> RecipesByOutput = new(() =>
    {
        var recipes = new Dictionary<string, (string[], bool)>(StringComparer.Ordinal);
        string path = Path.Combine(AppContext.BaseDirectory, "ContentData", "CraftingRecipes.json");
        if (!File.Exists(path)) return recipes;
        var file = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new();
        foreach (var (name, recipe) in file)
        {
            // Recipes are looked up by the item's own name: a bar's is not "Transmute (Fe)", nor a seed's "Wild Seeds (Sp)"
            // (the latter give ten at once anyway).
            if (name.StartsWith("Transmute", StringComparison.Ordinal)) continue;
            string[] fields = recipe.Split('/');
            if (fields.Length < 4) continue;
            string[] output = fields[2].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (output.Length > 0)
                recipes.TryAdd(fields[3] == "true" ? "big_craftable_" + output[0] : ObjectItemIds.ForIndex(output[0]),
                    (fields[0].Split(' ', StringSplitOptions.RemoveEmptyEntries), output.Length == 1));
        }
        return recipes;
    });

    /// <summary>
    /// Object.GetDeconstructorOutput: the ingredient worth most (sellToStorePrice x amount, the later one of equals) of a
    /// recipe that gives a single item; a Crab Pot gives 2 copper bars.
    /// </summary>
    private static (string Id, int Count)? DeconstructorOutput(StateDocument doc, string itemId, IItemCatalog catalog)
    {
        if (!RecipesByOutput.Value.TryGetValue(RecipeIngredients.BaseId(itemId), out var recipe) || !recipe.Single) return null;
        if (itemId == "object_710") return (ObjectItemIds.ForIndex(334), 2);
        (string, int)? best = null;
        long worth = -1;
        for (int i = 0; i + 1 < recipe.Ingredients.Length; i += 2)
        {
            if (!int.TryParse(recipe.Ingredients[i], out int index) || index < 0 ||
                !int.TryParse(recipe.Ingredients[i + 1], out int amount) ||
                !catalog.TryGet(ObjectItemIds.ForIndex(index), out var item)) continue;
            long value = (long)SalePrice(doc, item, catalog) * amount;
            if (value < worth) continue;
            worth = value;
            best = (item.Id, amount);
        }
        return best;
    }

    // ── Collecting, taking away ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Object.checkForAction: the product goes into the bag or, with no room, stays. Bee houses, worm bins, solar panels,
    /// tappers and the Crystalarium start again at once. No experience for any of it.
    /// </summary>
    private static string? CollectMachine(StateDocument doc, ObjectActionRequest input, IItemCatalog catalog, GameDb db)
    {
        var placed = FindPlaced(doc, input.ObjectId);
        if (placed == null) return "Không tìm thấy máy.";
        if (!NearObject(doc, placed.Location, placed.X, placed.Y)) return "Hãy lại gần máy.";
        if (!ValidMinute(input.Minute)) return "Thời gian không hợp lệ.";
        if (placed.Output == null) return "Máy đang trống.";
        if (GameMinute(doc, input.Minute) < placed.ReadyAt) return "Chưa xong.";
        if (placed.ItemId == CaskId) return TakeFromCask(doc, placed, catalog);
        if (placed.ItemId == BeeHouseId)
        {
            FlavourHoney(doc, placed, input.Minute, catalog, db);
            placed = FindPlaced(doc, input.ObjectId)!;
        }
        int count = Math.Max(1, placed.OutputCount);
        if (!catalog.TryGet(placed.Output!, out var item) || !CanAdd(doc.Inventory, item.Id, count, item.MaxStack, doc.BagSize))
            return GameErrors.BagFull;
        Add(doc.Inventory, item.Id, count, item.MaxStack, doc.BagSize);
        // The Crystalarium keeps a copy of what it made and starts the next one.
        Replace(doc, placed, MachineIndex(placed.ItemId) == MachineRules.Crystalarium
            ? placed with
            {
                OutputCount = 1, ReadyAt = MachineRules.ReadyAt(doc.GameDay, input.Minute,
                    MachineRules.CrystalariumMinutes(ShippingRules.IndexOf(placed.Output!)))
            }
            : StartProducing(placed, doc.GameDay, Random.Shared));
        return null;
    }

    /// <summary>
    /// Object.performToolAction (pickaxe, axe or hoe): the object comes off whatever it is doing. A finished product, a
    /// Crystalarium's gem and an Ostrich Incubator's egg come with it; work in progress is lost. What the bag cannot take
    /// falls on the ground.
    /// </summary>
    private static string? PickUpObject(StateDocument doc, ObjectActionRequest input, IItemCatalog catalog)
    {
        var placed = FindPlaced(doc, input.ObjectId);
        if (placed == null) return "Không tìm thấy đồ vật.";
        if (!NearObject(doc, placed.Location, placed.X, placed.Y)) return "Hãy lại gần đồ vật.";
        if (CoopEquipmentPickUpError(doc, ref placed, catalog) is string coopError) return coopError;
        if (MiniFridgePickUpError(doc, placed) is string fridgeError) return fridgeError;
        // Object.performToolAction, fragility 1: the Cookout Kit's fire breaks and gives nothing.
        if (placed.ItemId == CookoutFireId) { doc.Progress.PlacedObjects.Remove(placed); return null; }
        // Cask.performToolAction: a filled cask gives back what it holds and stays put.
        if (placed.ItemId == CaskId && placed.Output != null) return TakeFromCask(doc, placed, catalog, true);
        if (!catalog.TryGet(placed.ItemId, out var item)) return "Không tìm thấy đồ vật.";
        bool ready = ValidMinute(input.Minute) && GameMinute(doc, input.Minute) >= placed.ReadyAt;
        doc.Progress.PlacedObjects.Remove(placed);
        GiveOrDrop(doc, catalog, placed.Location, placed.X, placed.Y, item.Id, 1);
        if (placed.Output != null && (ready || MachineIndex(placed.ItemId) == MachineRules.Crystalarium))
            GiveOrDrop(doc, catalog, placed.Location, placed.X, placed.Y, placed.Output, Math.Max(1, placed.OutputCount));
        CarryScarecrowCount(doc, placed);
        return null;
    }

    /// <summary>
    /// GameLocation.makeHoeDirt: a tile with an object or a floor on it is not tilled. The stored soil sits one row
    /// above its map tile, the Greenhouse's shifted as well.
    /// </summary>
    private static bool ObjectOnSoil(StateDocument doc, int x, int y)
    {
        bool greenhouse = InGreenhouse(x, y);
        string location = greenhouse ? GreenhouseSoil.Location : "Farm";
        int mapX = greenhouse ? GreenhouseSoil.ToMapX(x) : x, mapY = (greenhouse ? GreenhouseSoil.ToMapY(y) : y) + 1;
        return doc.Progress.PlacedObjects.Any(item => item.Location == location && item.X == mapX && item.Y == mapY);
    }

    // ── Explosions ───────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// GameLocation.explode: every object on the blast's tiles is destroyed with what it holds and leaves nothing
    /// (destroyObject), except the coop's own incubator (fragility 2); a floor comes up as an item (Flooring.performToolAction).
    /// </summary>
    private static void ExplodePlacedObjects(StateDocument doc, string location, int x, int y, int radius)
    {
        var placed = doc.Progress.PlacedObjects;
        if (!placed.Any(item => item.Location == location)) return;
        var tiles = BlastTiles(radius).Select(tile => (x + tile.X, y + tile.Y)).ToHashSet();
        for (int i = placed.Count - 1; i >= 0; i--)
        {
            var item = placed[i];
            if (item.Location != location) continue;
            if (IsFloor(item.ItemId))
            {
                // Terrain features go by the blast's whole square.
                if (Math.Abs(item.X - x) > radius || Math.Abs(item.Y - y) > radius || radius / 2 <= 0) continue;
                placed.RemoveAt(i);
                Drop(doc, location, item.X, item.Y, item.ItemId, 1);
                continue;
            }
            if (!tiles.Contains((item.X, item.Y)) || IsBuiltInIncubator(doc, item)) continue;
            placed.RemoveAt(i);
            doc.Chests.RemoveAll(chest => chest.Id == item.Id);
        }
    }

    /// <summary>The tiles GameLocation.explode hits around the bomb, walking Game1.getCircleOutlineGrid as it does.</summary>
    internal static List<(int X, int Y)> BlastTiles(int radius)
    {
        int size = radius * 2 + 1;
        var outline = new bool[size, size];
        int f = 1 - radius, stepX = 1, stepY = -2 * radius, a = 0, b = radius;
        outline[radius, radius + radius] = outline[radius, 0] = outline[radius + radius, radius] = outline[0, radius] = true;
        while (a < b)
        {
            if (f >= 0) { b--; stepY += 2; f += stepY; }
            a++;
            stepX += 2;
            f += stepX;
            outline[radius + a, radius + b] = outline[radius - a, radius + b] = outline[radius + a, radius - b] =
                outline[radius - a, radius - b] = outline[radius + b, radius + a] = outline[radius - b, radius + a] =
                outline[radius + b, radius - a] = outline[radius - b, radius - a] = true;
        }
        var tiles = new List<(int, int)>();
        bool inside = false;
        for (int i = 0; i < size; i++)
        for (int j = 0; j < size; j++)
        {
            bool hit = false;
            if (i == 0 || j == 0 || i == size - 1 || j == size - 1) inside = outline[i, j];
            else if (outline[i, j])
            {
                inside = !inside;
                hit = !inside;
            }
            if (inside || hit) tiles.Add((i - radius, j - radius));
        }
        return tiles;
    }
}
