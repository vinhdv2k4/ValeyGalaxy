using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;

public static partial class GameStateEndpoints
{
    private const int MaxBagSize = 36;
    // Anti-cheat caps for mine claims (see /api/game/resources/collect).
    private const int MaxMineVisitsPerDay = 60;
    private const int MaxGemsPerDay = 25;
    private const int MaxGeodesPerDay = 60;
    private static readonly string[] MineGems =
        ["object_60", "object_62", "object_64", "object_66", "object_68", "object_70", "object_72", "object_74"];
    private static readonly string[] MineGeodes = ["object_535", "object_536", "object_537", "object_749"];
    private static readonly HashSet<string> MonsterLoot = new(StringComparer.Ordinal)
    {
        "object_766", "object_767", "object_684", "object_768", "object_80", "object_84", "object_86",
        "object_92", "object_96", "object_97", "object_98", "object_99", "object_105", "object_106",
        "object_108", "object_114", "object_153", "object_156", "object_157", "object_203", "object_273",
        "object_280", "object_286", "object_287", "object_288", "object_338", "object_412", "object_414",
        "object_433", "object_579", "object_717", "object_732", "object_770", "object_814"
    };
    private const int ChestSize = 36;
    private const int ChestWoodCost = 50;
    private const long MoneyLimit = 999_999_999;
    private static readonly Lazy<GuildStockFile> GuildStock = new(() =>
        JsonSerializer.Deserialize<GuildStockFile>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "AdventureGuildStock.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ?? throw new InvalidDataException("Adventurer's Guild stock is missing."));

    private sealed record GuildStockFile(GuildStockEntry[] Offers, Dictionary<string, int>? Resale);
    private sealed record GuildStockEntry(string ItemId, int Price, int Floor, int CombatLevel, int SellPrice);
    private static readonly Lazy<Dictionary<int, MineTreasureReward>> MineTreasure = new(() =>
        (JsonSerializer.Deserialize<MineTreasureFile>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContentData", "MineTreasureRewards.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ?? throw new InvalidDataException("Mine treasure rewards are missing.")).Rewards.ToDictionary(reward => reward.Floor));

    private sealed record MineTreasureFile(MineTreasureReward[] Rewards);
    private sealed record MineTreasureReward(int Floor, int X, int Y, string ItemId, int Amount, bool Special);

    public static async Task EnsureStateTable(GameDb db)
    {
        // Existing account databases were originally created with EnsureCreated.
        // Add this aggregate table without dropping or recreating their accounts.
        var pg = db.Database.IsNpgsql();
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "PlayerStates" ("UserId" uuid NOT NULL PRIMARY KEY, "Money" bigint NOT NULL, "BagSize" integer NOT NULL DEFAULT 12, "InventoryJson" text NOT NULL, "ChestsJson" text NOT NULL, "RecentRequestsJson" text NOT NULL, "Version" integer NOT NULL)"""
            : """CREATE TABLE IF NOT EXISTS "PlayerStates" ("UserId" TEXT NOT NULL PRIMARY KEY, "Money" INTEGER NOT NULL, "BagSize" INTEGER NOT NULL DEFAULT 12, "InventoryJson" TEXT NOT NULL, "ChestsJson" TEXT NOT NULL, "RecentRequestsJson" TEXT NOT NULL, "Version" INTEGER NOT NULL)""");
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "ProcessedGameRequests" ("UserId" uuid NOT NULL, "RequestId" uuid NOT NULL, "CreatedUtc" timestamp with time zone NOT NULL, PRIMARY KEY ("UserId", "RequestId"))"""
            : """CREATE TABLE IF NOT EXISTS "ProcessedGameRequests" ("UserId" TEXT NOT NULL, "RequestId" TEXT NOT NULL, "CreatedUtc" TEXT NOT NULL, PRIMARY KEY ("UserId", "RequestId"))""");
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "FishingAttempts" ("Id" uuid NOT NULL PRIMARY KEY, "UserId" uuid NOT NULL, "FishItemId" text NOT NULL, "Size" integer NOT NULL, "StartedUtc" timestamp with time zone NOT NULL, "ClaimedUtc" timestamp with time zone)"""
            : """CREATE TABLE IF NOT EXISTS "FishingAttempts" ("Id" TEXT NOT NULL PRIMARY KEY, "UserId" TEXT NOT NULL, "FishItemId" TEXT NOT NULL, "Size" INTEGER NOT NULL, "StartedUtc" TEXT NOT NULL, "ClaimedUtc" TEXT)""");
        await db.Database.ExecuteSqlRawAsync("""CREATE INDEX IF NOT EXISTS "IX_FishingAttempts_UserId_StartedUtc" ON "FishingAttempts" ("UserId", "StartedUtc")""");
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "FishingTreasures" ("AttemptId" uuid NOT NULL PRIMARY KEY, "UserId" uuid NOT NULL, "ClaimedUtc" timestamp with time zone)"""
            : """CREATE TABLE IF NOT EXISTS "FishingTreasures" ("AttemptId" TEXT NOT NULL PRIMARY KEY, "UserId" TEXT NOT NULL, "ClaimedUtc" TEXT)""");
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "FishingCatchBonuses" ("AttemptId" uuid NOT NULL PRIMARY KEY, "UserId" uuid NOT NULL, "ExtraFish" integer NOT NULL)"""
            : """CREATE TABLE IF NOT EXISTS "FishingCatchBonuses" ("AttemptId" TEXT NOT NULL PRIMARY KEY, "UserId" TEXT NOT NULL, "ExtraFish" INTEGER NOT NULL)""");
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "ResourceClaims" ("UserId" uuid NOT NULL, "Day" text NOT NULL, "Location" text NOT NULL, "TileX" integer NOT NULL, "TileY" integer NOT NULL, "ItemId" text NOT NULL, "Amount" integer NOT NULL, PRIMARY KEY ("UserId", "Day", "Location", "TileX", "TileY", "ItemId"))"""
            : """CREATE TABLE IF NOT EXISTS "ResourceClaims" ("UserId" TEXT NOT NULL, "Day" TEXT NOT NULL, "Location" TEXT NOT NULL, "TileX" INTEGER NOT NULL, "TileY" INTEGER NOT NULL, "ItemId" TEXT NOT NULL, "Amount" INTEGER NOT NULL, PRIMARY KEY ("UserId", "Day", "Location", "TileX", "TileY", "ItemId"))""");
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "FarmCropStates" ("UserId" uuid NOT NULL, "TileX" integer NOT NULL, "TileY" integer NOT NULL, "SeedItemId" text NOT NULL, "HarvestItemId" text NOT NULL, "ReadyUtc" timestamp with time zone NOT NULL, "RegrowDays" integer NOT NULL, PRIMARY KEY ("UserId", "TileX", "TileY"))"""
            : """CREATE TABLE IF NOT EXISTS "FarmCropStates" ("UserId" TEXT NOT NULL, "TileX" INTEGER NOT NULL, "TileY" INTEGER NOT NULL, "SeedItemId" TEXT NOT NULL, "HarvestItemId" TEXT NOT NULL, "ReadyUtc" TEXT NOT NULL, "RegrowDays" INTEGER NOT NULL, PRIMARY KEY ("UserId", "TileX", "TileY"))""");
        await db.Database.ExecuteSqlRawAsync(pg
            ? """CREATE TABLE IF NOT EXISTS "NpcFriendships" ("UserId" uuid NOT NULL, "NpcName" text NOT NULL, "Points" integer NOT NULL, "LastGiftDay" integer NOT NULL, "GiftWeek" integer NOT NULL, "GiftsThisWeek" integer NOT NULL, PRIMARY KEY ("UserId", "NpcName"))"""
            : """CREATE TABLE IF NOT EXISTS "NpcFriendships" ("UserId" TEXT NOT NULL, "NpcName" TEXT NOT NULL, "Points" INTEGER NOT NULL, "LastGiftDay" INTEGER NOT NULL, "GiftWeek" INTEGER NOT NULL, "GiftsThisWeek" INTEGER NOT NULL, PRIMARY KEY ("UserId", "NpcName"))""");
        if (pg)
        {
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "BagSize" integer NOT NULL DEFAULT 12""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "ShippingJson" text NOT NULL DEFAULT '[]'""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "GameDay" integer NOT NULL DEFAULT 1""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "DeepestMineFloor" integer NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "SessionJson" text NOT NULL DEFAULT ''""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "SkillsJson" text NOT NULL DEFAULT '[0,0,0,0,0]'""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "ProgressJson" text NOT NULL DEFAULT '{{}}'""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "TotalEarnings" bigint NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "RentDebt" bigint NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "TodayEarnings" bigint NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "TodayKey" text NOT NULL DEFAULT ''""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "PrevEarnings" bigint NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "PlayerStates" ADD COLUMN IF NOT EXISTS "PrevKey" text NOT NULL DEFAULT ''""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "FarmCropStates" ADD COLUMN IF NOT EXISTS "ReadyGameDay" integer NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "FarmCropStates" ADD COLUMN IF NOT EXISTS "HasHarvested" boolean NOT NULL DEFAULT false""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "FarmCropStates" ADD COLUMN IF NOT EXISTS "DaysToGrow" integer NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "FarmCropStates" ADD COLUMN IF NOT EXISTS "GrowthDays" integer NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "FarmCropStates" ADD COLUMN IF NOT EXISTS "RegrowDaysLeft" integer NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "FarmCropStates" ADD COLUMN IF NOT EXISTS "IsWatered" boolean NOT NULL DEFAULT false""");
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "FarmCropStates" ADD COLUMN IF NOT EXISTS "IsDead" boolean NOT NULL DEFAULT false""");
        }
        else
        {
            await db.Database.OpenConnectionAsync();
            try
            {
                using var command = db.Database.GetDbConnection().CreateCommand();
                command.CommandText = """PRAGMA table_info("PlayerStates")""";
                using var reader = await command.ExecuteReaderAsync();
                var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (await reader.ReadAsync())
                    columns.Add(reader.GetString(1));
                await reader.DisposeAsync();
                if (!columns.Contains("BagSize"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "BagSize" INTEGER NOT NULL DEFAULT 12""");
                if (!columns.Contains("ShippingJson"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "ShippingJson" TEXT NOT NULL DEFAULT '[]'""");
                if (!columns.Contains("GameDay"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "GameDay" INTEGER NOT NULL DEFAULT 1""");
                if (!columns.Contains("DeepestMineFloor"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "DeepestMineFloor" INTEGER NOT NULL DEFAULT 0""");
                if (!columns.Contains("SessionJson"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "SessionJson" TEXT NOT NULL DEFAULT ''""");
                if (!columns.Contains("SkillsJson"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "SkillsJson" TEXT NOT NULL DEFAULT '[0,0,0,0,0]'""");
                if (!columns.Contains("ProgressJson"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "ProgressJson" TEXT NOT NULL DEFAULT '{{}}'""");
                if (!columns.Contains("TotalEarnings"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "TotalEarnings" INTEGER NOT NULL DEFAULT 0""");
                if (!columns.Contains("RentDebt"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "RentDebt" INTEGER NOT NULL DEFAULT 0""");
                if (!columns.Contains("TodayEarnings"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "TodayEarnings" INTEGER NOT NULL DEFAULT 0""");
                if (!columns.Contains("TodayKey"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "TodayKey" TEXT NOT NULL DEFAULT ''""");
                if (!columns.Contains("PrevEarnings"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "PrevEarnings" INTEGER NOT NULL DEFAULT 0""");
                if (!columns.Contains("PrevKey"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "PlayerStates" ADD COLUMN "PrevKey" TEXT NOT NULL DEFAULT ''""");
                command.CommandText = """PRAGMA table_info("FarmCropStates")""";
                using var cropReader = await command.ExecuteReaderAsync();
                bool hasReadyGameDay = false;
                bool hasHarvested = false;
                var cropColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (await cropReader.ReadAsync())
                {
                    cropColumns.Add(cropReader.GetString(1));
                    hasReadyGameDay |= string.Equals(cropReader.GetString(1), "ReadyGameDay",
                        StringComparison.OrdinalIgnoreCase);
                    hasHarvested |= string.Equals(cropReader.GetString(1), "HasHarvested",
                        StringComparison.OrdinalIgnoreCase);
                }
                await cropReader.DisposeAsync();
                if (!hasReadyGameDay)
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "FarmCropStates" ADD COLUMN "ReadyGameDay" INTEGER NOT NULL DEFAULT 0""");
                if (!hasHarvested)
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "FarmCropStates" ADD COLUMN "HasHarvested" INTEGER NOT NULL DEFAULT 0""");
                if (!cropColumns.Contains("DaysToGrow"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "FarmCropStates" ADD COLUMN "DaysToGrow" INTEGER NOT NULL DEFAULT 0""");
                if (!cropColumns.Contains("GrowthDays"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "FarmCropStates" ADD COLUMN "GrowthDays" INTEGER NOT NULL DEFAULT 0""");
                if (!cropColumns.Contains("RegrowDaysLeft"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "FarmCropStates" ADD COLUMN "RegrowDaysLeft" INTEGER NOT NULL DEFAULT 0""");
                if (!cropColumns.Contains("IsWatered"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "FarmCropStates" ADD COLUMN "IsWatered" INTEGER NOT NULL DEFAULT 0""");
                if (!cropColumns.Contains("IsDead"))
                    await db.Database.ExecuteSqlRawAsync(
                        """ALTER TABLE "FarmCropStates" ADD COLUMN "IsDead" INTEGER NOT NULL DEFAULT 0""");
            }
            finally { await db.Database.CloseConnectionAsync(); }
        }
        // Older saves inferred growth from wall-clock UTC, even while the player
        // stayed in the farmhouse. That can make day-one seeds instantly ripe.
        // ReadyGameDay == 0 identifies crops that have not yet been reconciled
        // with the owner's personal, watered game-day progression.
        var legacyCrops = await db.FarmCropStates
            .Where(c => c.DaysToGrow == 0 || c.ReadyGameDay == 0).ToListAsync();
        var playerDays = await db.PlayerStates.AsNoTracking()
            .Select(s => new { s.UserId, s.GameDay })
            .ToDictionaryAsync(s => s.UserId, s => Math.Max(1, s.GameDay));
        foreach (var crop in legacyCrops)
        {
            int daysToGrow = crop.SeedItemId switch
            {
                "seeds_parsnip" => 4,
                "seeds_potato" => 6,
                "seeds_green_bean" => 10,
                "seeds_cauliflower" => 12,
                _ => 0
            };
            if (daysToGrow == 0) continue;
            bool firstMigration = crop.DaysToGrow == 0;
            crop.DaysToGrow = daysToGrow;
            int gameDay = playerDays.GetValueOrDefault(crop.UserId, 1);
            if (crop.HasHarvested && crop.RegrowDays > 0)
                crop.RegrowDaysLeft = crop.RegrowDays;
            else
                crop.GrowthDays = firstMigration ? 0 :
                    Math.Clamp(crop.GrowthDays, 0, Math.Min(daysToGrow, gameDay - 1));
            crop.ReadyGameDay = gameDay + (crop.HasHarvested && crop.RegrowDays > 0
                ? crop.RegrowDaysLeft : daysToGrow - crop.GrowthDays);
        }
        if (legacyCrops.Count > 0) await db.SaveChangesAsync();
    }

    public static void MapGameState(this WebApplication app)
    {
        app.MapGet("/api/game/state", async (HttpRequest request, GameDb db, IItemCatalog catalog) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            var state = await Load(db, userId.Value);
            var doc = Decode(state);
            await HydrateLegacyProgress(db, doc);
            return Results.Ok(Snapshot(doc, state.Version, catalog) with
            {
                Session = PlayerSession.ForDay(state.SessionJson, doc.GameDay) is { } saved ? saved with { DayMs = saved.ClockMs } : null,
                PlayedMs = PlayerSession.Parse(state.SessionJson)?.PlayedMs ?? 0
            });
        });

        // Saved whenever the player leaves the game (quit, back to title) and periodically, so
        // the next login resumes in the same place instead of waking up in bed at 6:00.
        app.MapPost("/api/game/session", async (HttpRequest request, PlayerSession input, GameDb db,
            IConfiguration configuration, IHostEnvironment environment) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            var state = await Load(db, userId.Value);
            string? error = input.Validate(state.GameDay);
            if (error != null) return Results.BadRequest(new ApiError(error));
            // The clock only runs forward within a day: a saved session cannot wind it back to
            // morning (admins may, to test with the time panel).
            var previous = PlayerSession.ForDay(state.SessionJson, state.GameDay);
            var now = DateTime.UtcNow;
            bool admin = await AdminAccess.IsAdmin(db, userId.Value);
            input = input with { DayMs = Math.Clamp(input.ClockMs, 0, DayClock.LengthMs) };
            if (DayClock.Enforced(configuration, environment) && !admin)
            {
                // The server's own clock, whatever the client's shows; the client puts itself right from the answer.
                long dayMs = DayClock.Resolve(previous, state.GameDay, input.ClockMs, input.Run, now,
                    PlayerProgress.FromJson(state.ProgressJson).LastDayAdvancedUtc);
                input = input with { DayMs = dayMs, Time = DayClock.TimeAt(dayMs) };
            }
            else if (previous != null && input.Time < previous.Time && !admin)
                return Results.BadRequest(new ApiError("Giờ trong ngày không thể lùi lại."));
            input = input with
            {
                RestEnergy = Math.Clamp(Math.Max(input.RestEnergy, previous?.RestEnergy ?? 0), 0, Balance.Day.RestEnergyPerDay)
            };
            string json = JsonSerializer.Serialize(input.CountPlayed(state.SessionJson, now));
            await using var transaction = await db.BeginGameTransactionAsync();
            await db.PlayerStates.Where(s => s.UserId == userId.Value)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.SessionJson, json));
            await transaction.CommitAsync();
            return Results.Ok(new SessionSaved(input.ClockMs, input.RestEnergy));
        });

        MapFarmLand(app);
        MapRanch(app);

        MapNaturalResources(app);
        MapPlacedObjects(app);
        MapFruitTrees(app);
        MapCritterShakes(app);
        MapTrain(app);
        MapChestActions(app);
        MapBundles(app);
        MapMineProgress(app);
        MapMineObjects(app);
        MapProfessions(app);
        MapJojaRoute(app);
        MapForage(app);
        MapArtifactSpots(app);
        MapCooking(app);
        MapMillJunimo(app);
        MapStableHorse(app);
        MapFishPonds(app);
        MapWizardBuildings(app);
        MapSecrets(app);
        MapValleyStory(app);
        // EmoteSelector: an emote for one of the emote menu's eight places.
        app.MapPost("/api/game/emotes/favorite", async (HttpRequest request, EmoteFavoriteRequest input, GameDb db) =>
            await Change(request, db, input.RequestId, doc => FarmerEmotes.SetFavorite(doc.Progress, input.Index, input.Emote)));

        app.MapPost("/api/game/mine/treasure", async (HttpRequest request, MineTreasureRequest input,
            GameDb db, IItemCatalog catalog) => await Change(request, db, input.RequestId, doc =>
            {
                if (!MineTreasure.Value.TryGetValue(input.Floor, out var reward))
                    return "Tầng này không có phần thưởng.";
                if (doc.Progress.ClaimedMineChests.Contains(input.Floor))
                    return "Bạn đã mở rương này rồi.";
                // Reaching a floor is recorded by the server (RecordMineArrival); a reported
                // position alone must not open a chest further down.
                if (input.Floor > doc.DeepestMineFloor)
                    return "Bạn chưa xuống tới tầng mỏ này.";
                if (!WorldSessionEndpoints.IsPlayerNearPosition(doc.UserId, input.Floor.ToString(),
                    reward.X + 0.5f, -reward.Y + 0.5f, 2.25f))
                    return "Hãy đứng cạnh rương rồi thử lại.";
                // The Stardrop is consumed immediately and the Skull Key is a wallet unlock.
                if (!reward.Special)
                {
                    if (!catalog.TryGet(reward.ItemId, out var item))
                        return "Phần thưởng này không còn.";
                    if (!CanAdd(doc.Inventory, item.Id, reward.Amount, item.MaxStack, doc.BagSize))
                        return "Hãy dọn chỗ trong túi đồ.";
                    Add(doc.Inventory, item.Id, reward.Amount, item.MaxStack, doc.BagSize);
                }
                doc.Progress.ClaimedMineChests.Add(input.Floor);
                return null;
            }));

        MapDailyEventEndpoints(app);
        MapMilestones(app);
        MapPassOut(app);

        var bedClock = MachineClock.From(app);
        app.MapPost("/api/game/day/advance", async (HttpRequest request,
            AdvanceDayRequest input, GameDb db, IConfiguration configuration, IHostEnvironment environment,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (input.Day != doc.GameDay + 1) return "Ngày trong game chưa đồng bộ, hãy thử lại.";
                // A few real seconds between two nights in any case (Game:MinSecondsPerDay; 20 s by default in production).
                int minSeconds = configuration.GetValue<int?>("Game:MinSecondsPerDay") ??
                    (environment.IsProduction() ? 20 : 0);
                var now = DateTime.UtcNow;
                if (minSeconds > 0 && doc.Progress.LastDayAdvancedUtc is DateTime last &&
                    last <= now && (now - last).TotalSeconds < minSeconds)
                    return "Ngày mới chưa thể bắt đầu ngay, hãy thử lại sau ít giây.";
                int claimedBedTime = input.BedTime;
                if (DayClock.Enforced(configuration, environment))
                {
                    // The ten real minutes to play before a day can be slept through, by the server's own clock.
                    bool admin = AdminAccess.IsAdmin(db.Users.Find(doc.UserId));
                    long dayMs = admin ? Math.Clamp(input.DayMs, 0, DayClock.LengthMs) : DayClock.Resolve(
                        PlayerSession.ForDay(doc.SessionJson, doc.GameDay), doc.GameDay, input.DayMs, input.Run, now,
                        doc.Progress.LastDayAdvancedUtc);
                    if (!(admin && input.SkipDayLock) && DayClock.SleepRefusal(dayMs) is string early) return early;
                    claimedBedTime = DayClock.TimeAt(dayMs);
                }
                // The bedtime, held to what the clock can have reached.
                int bedTime = NightClock(bedClock, doc, claimedBedTime, db);
                doc.Progress.LastDayAdvancedUtc = now;
                doc.LedgerDay = doc.GameDay;
                // ── 1. The day's sales ──
                // Before the night's shipping is paid.
                PassOutNight(doc, input, configuration, environment, db);
                long proceeds = 0;
                foreach (var entry in doc.Shipping)
                {
                    if (entry.Amount < 1 || entry.UnitPrice < 0) return "Dữ liệu thùng hàng không hợp lệ.";
                    long value = (long)entry.Amount * entry.UnitPrice;
                    CountSeasonSale(doc, entry.ItemId, entry.Amount, entry.UnitPrice);
                    proceeds = Math.Min(MoneyLimit, proceeds + value);
                    GameProgression.RecordShipment(doc.Progress, entry.ItemId, entry.Amount);
                    SpecialOrders.Count(doc.Progress, OrderGoal.Ship, entry.ItemId, entry.Amount);
                }
                // Gold past the cap is lost rather than refusing to end the day (which would leave
                // a rich farmer unable to ever sleep again).
                doc.Gain(proceeds, MoneyReason.Shipping);
                Earn(doc, proceeds);
                doc.Shipping.Clear();
                MarketNight(doc);
                doc.Progress.LastShippedTaken = false;
                bool rainToday = DailyEvents.FarmWeather.IsRain(WeatherForDay(doc.UserId, doc.GameDay));
                bool rainTomorrow = DailyEvents.FarmWeather.IsRain(WeatherForDay(doc.UserId, input.Day));
                int endedDay = doc.GameDay;
                StowHeldItem(doc, catalog);
                doc.GameDay = input.Day;
                CookoutMorning(doc);
                RecipeLettersMorning(doc, endedDay);
                // Farmer.dayupdate (house upgrades) and Cask.DayUpdate.
                HouseCellarMorning(doc, endedDay, input.Day);
                PetMorning(doc, endedDay, rainToday, rainTomorrow);
                CaveMorning(doc, input.Day);
                FruitTreeMorning(db, doc, endedDay, input.Day, bedTime);
                MachinesMorning(doc, input.Day, bedTime, rainTomorrow);
                GiantCropCrowMorning(doc, db, endedDay, input.Day);
                MillMorning(doc);
                HorseMorning(doc);
                FishPondMorning(doc, catalog, input.Day);
                ShopShelfMorning(doc);
                FriendshipMorning(doc, db, endedDay, input.Day);
                CommunityUpgradeMorning(doc, db, input.Day);
                SpecialOrdersMorning(doc, catalog);
                GrangeMorning(doc, input.Day);
                if (new DailyEvents.FarmDate(doc.GameDay) is { DayOfYear: 2 }) PlaceStoneJunimo(doc);
                QuestJournal.EndDay(doc.Progress);
                EnsureQuestBoard(doc, catalog);
                var sprinkled = SprinklerTiles(doc);
                var retainRandom = new Random(HashCode.Combine(doc.UserId, input.Day));
                // Retaining soil, or land near water (whichever is better).
                bool Retains(FarmSoilTile? soil)
                {
                    if (soil == null) return false;
                    double chance = soil.Fertilizer == null ? 0 : Artisan.Value.Fertilizers.Retain.GetValueOrDefault(soil.Fertilizer);
                    chance = Math.Max(chance, LandKeepsWater(doc, soil.TileX, soil.TileY));
                    return chance > 0 && retainRandom.NextDouble() < chance;
                }
                foreach (var pair in doc.Progress.FarmSoil.ToArray())
                {
                    var soil = pair.Value;
                    bool wet = sprinkled.Contains((soil.TileX, soil.TileY + 1)) ||
                               (soil.WateredDay == endedDay || RainedOn(rainToday, soil.TileX, soil.TileY)) && Retains(soil);
                    if (wet) doc.Progress.FarmSoil[pair.Key] = soil with { WateredDay = input.Day };
                }
                // ── 2. The crops ──
                string newSeason = new DailyEvents.FarmDate(input.Day).Season;
                bool seasonChanged = new DailyEvents.FarmDate(endedDay).Season != newSeason;
                var livingCropTiles = new HashSet<int>();
                var cropTiles = new HashSet<int>();
                var nightCropList = db.FarmCropStates.Where(c => c.UserId == doc.UserId).ToList();
                // Game1.newSeason runs every location's seasonUpdate before the night's dayUpdate.
                if (seasonChanged) SeasonUpdateFertilizer(doc, nightCropList, newSeason);
                foreach (var crop in nightCropList)
                {
                    if (db.Entry(crop).State == EntityState.Deleted) continue;
                    // The greenhouse is out of the rain and out of the seasons.
                    bool greenhouse = InGreenhouse(crop.TileX, crop.TileY);
                    bool wateredToday = crop.IsWatered || RainedOn(rainToday, crop.TileX, crop.TileY);
                    // Crop.newDay: a crop out of its season withers overnight, except under glass.
                    // It stays on the tile until the farmer clears it.
                    if (!greenhouse && !crop.IsDead && DiesOutdoors(crop.HarvestItemId, newSeason)) crop.IsDead = true;
                    // HoeDirt.dayUpdate: a winter night outdoors takes the crop (dead or alive) off the soil.
                    if (!greenhouse && DestroyedByWinter(crop.HarvestItemId, newSeason))
                    {
                        crop.IsWatered = RainedOn(rainTomorrow, crop.TileX, crop.TileY) ||
                                         sprinkled.Contains((crop.TileX, crop.TileY + 1)) ||
                                         wateredToday && Retains(SoilUnder(doc, crop));
                        DestroyCrop(db, doc, crop);
                        continue;
                    }
                    cropTiles.Add(FarmTileKey(crop.TileX, crop.TileY));
                    if (crop.IsDead)
                    {
                        crop.IsWatered = false;
                        continue;
                    }
                    livingCropTiles.Add(FarmTileKey(crop.TileX, crop.TileY));
                    if (crop.DaysToGrow > 0 && wateredToday)
                    {
                        if (crop.HasHarvested && crop.RegrowDaysLeft > 0)
                            crop.RegrowDaysLeft--;
                        else if (!crop.HasHarvested && crop.GrowthDays < crop.DaysToGrow)
                            crop.GrowthDays++;
                    }
                    var cropSoil = doc.Progress.FarmSoil.GetValueOrDefault(FarmTileKey(crop.TileX, crop.TileY));
                    crop.IsWatered = RainedOn(rainTomorrow, crop.TileX, crop.TileY) || sprinkled.Contains((crop.TileX, crop.TileY + 1)) ||
                                     wateredToday && Retains(cropSoil);
                }
                // ── 3. The animals: the evening and night of the day that ended, then the barns' machines ──
                HeaterEvening(doc, endedDay, bedTime);
                UpdateRanchAnimals(doc, endedDay, rainToday);
                CoopEquipmentMorning(doc, catalog);
                // ── 4. The land ──
                ChargeRent(db, doc, input.Day);
                // ── The season board: after the day's sales, before the day is summed up ──
                FinishSeason(db, doc, endedDay);
                doc.Progress.LastDaySummary = SummarizeDay(db, doc, endedDay);
                // ── 5. The new day: its night event, ground and weeds ──
                doc.LedgerDay = 0;
                // One night event at most (Utility.pickFarmEvent): a Community Center repair comes
                // before the crop fairy, who then waits for another night.
                var repair = CommunityRewards.PickNightScene(doc, endedDay, input.Day, rainTomorrow);
                if (repair != null) doc.Progress.LastNightEvent = repair;
                // SoundInTheNightEvent(4), before anything else: the earthquake that opens the railroad.
                else if (input.Day == EarthquakeDay) Secrets(doc).LastFarmEvent = new FarmEventRecord(input.Day, "earthquake", 0, 0);
                else
                {
                    // A crop fairy won on the leaderboard comes first; otherwise the night may bring a
                    // random event (Secrets.cs).
                    var nightCrops = db.FarmCropStates.Local.Where(c => c.UserId == doc.UserId).ToList();
                    // No farm event tonight: Utility.pickPersonalFarmEvent may bring a barn birth.
                    // "Game:RandomNightEvents" (default on, off in the "Testing" environment) controls the random rolls;
                    // the admin night_event command and the leaderboard fairy still run.
                    bool randomNights = configuration.GetValue<bool?>("Game:RandomNightEvents") ?? !environment.IsEnvironment("Testing");
                    if (FairyVisit(doc, nightCrops, input.Day) == 0 && randomNights && !RandomFarmEvent(doc, nightCrops, input.Day, db, rainTomorrow))
                        AnimalBirthNight(doc, input.Day);
                }
                CapsuleMorning(doc);
                // GameLocation.HandleGrassGrowth on day 1: tilled farm ground without a crop goes back
                // to plain ground (80% of tiles); a withered crop keeps its soil. The greenhouse's beds stay.
                if (seasonChanged) ClearEmptyDirtOnNewMonth(doc, cropTiles, input.Day);
                FarmDebrisMorning(doc, input.Day);
                FarmDailyDebris(db, doc, input.Day, seasonChanged);
                ArtifactSpotsMorning(doc, seasonChanged);
                ForgetOldRows(db, doc.UserId, input.Day);
                return null;
            }));

        app.MapPost("/api/game/consume", async (HttpRequest request, ConsumeFoodRequest input, GameDb db,
            IItemCatalog catalog) =>
            await Change(request, db, input.RequestId, doc =>
            {
                if (input.Slot < 0 || input.Slot >= doc.BagSize || string.IsNullOrWhiteSpace(input.ItemId))
                    return "Món ăn không hợp lệ.";
                var stack = doc.Inventory.Find(s => s.Slot == input.Slot);
                bool stardrop = stack?.ItemId == StardropId;
                if (stack == null || stack.Amount <= 0 || stack.ItemId != input.ItemId ||
                    !catalog.TryGet(stack.ItemId, out var item) || !stardrop && !GameObjectData.CanBeEaten(item))
                    return "Món ăn không còn trong túi.";
                // Farmer.eatObject for a Stardrop: +34 maximum energy for good, counted here so
                // the client's maximum always comes from the server.
                if (stardrop)
                {
                    if (doc.Progress.StardropsEaten >= MaxStardropsEaten)
                        return "Bạn đã ăn đủ Stardrop, năng lượng không thể tăng thêm.";
                    doc.Progress.StardropsEaten++;
                }
                stack.Amount--;
                if (stack.Amount == 0) doc.Inventory.Remove(stack);
                return null;
            }));

        MapFishing(app);
        MapSlingshot(app);
        MapMuseum(app);
        MapEquipment(app);
        MapDesertBus(app);
        MapQuests(app);
        MapSpecialOrders(app);
        MapSecretNotes(app);
        MapNpcFriendships(app);
        MapNpcDialogue(app);
        MapGrandpaSecret(app);
        MapInventory(app);
        MapFarming(app);
        MapGiantCrops(app);
        MapTrading(app);
        MapTownServices(app);
        MapTownShops(app);
        MapGuild(app);
        MapHouseCellar(app);
    }

    /// <summary>
    /// The starter lot's rent, every week overnight: no bill to accept. Whatever the farmer cannot cover stays owed
    /// and is taken on a later morning.
    /// </summary>
    private static void ChargeRent(GameDb db, StateDocument doc, int newDay)
    {
        long billed = 0;
        int discount = 0;
        if ((newDay - 1) % TvEconomyEndpoints.BaseFarmRentDays == 0)
        {
            discount = UseRentDiscount(db, doc.UserId);
            billed = TvEconomyEndpoints.BaseFarmRentPrice * (100 - discount) / 100;
            doc.RentDebt = Math.Min(long.MaxValue - billed, doc.RentDebt) + billed;
        }
        if (doc.RentDebt <= 0 && discount == 0) return;
        long paid = Math.Min(doc.Money, doc.RentDebt);
        doc.Spend(paid, MoneyReason.Rent);
        doc.RentDebt -= paid;
        if (paid > 0 || billed > 0 || discount > 0)
            doc.Progress.LastRentCharge = new RentCharge(newDay, billed, paid, doc.RentDebt, discount);
    }

    private static async Task<IResult> Change(HttpRequest request, GameDb db, Guid requestId,
                                               Func<StateDocument, string?> operation, bool includeFarmTileLimit = false)
    {
        var userId = await AuthTokens.ResolveUserId(request, db);
        if (userId == null) return Results.Unauthorized();
        if (requestId == Guid.Empty) return Results.BadRequest(new ApiError("Thiếu mã yêu cầu."));
        await using var transaction = await db.BeginGameTransactionAsync();
        var state = await Load(db, userId.Value);
        var doc = Decode(state);
        await HydrateLegacyProgress(db, doc);
        LearnHeartRecipes(doc);
        var catalog = request.HttpContext.RequestServices.GetRequiredService<IItemCatalog>();
        GameSnapshot CurrentSnapshot() => Snapshot(doc, state.Version, catalog,
            includeFarmTileLimit ? FarmTileLimit(db, doc.UserId, DateTime.UtcNow) : null);
        if (doc.RecentRequests.Contains(requestId) ||
            await db.ProcessedGameRequests.AnyAsync(r => r.UserId == userId && r.RequestId == requestId))
            return Results.Ok(CurrentSnapshot());
        var questMark = MarkQuests(doc);
        var error = operation(doc);
        if (error != null) return Results.BadRequest(new ApiError(error));
        CommunityRewards.Apply(doc, db);
        AfterQuestAction(doc, questMark, db);
        RecordMuseumFinds(doc, catalog);
        ForgetTackleWear(doc);
        GameProgression.Evaluate(doc.Progress, doc.TotalEarnings, HouseLevel(doc, doc.GameDay));
        doc.RecentRequests.Add(requestId);
        if (doc.RecentRequests.Count > 100) doc.RecentRequests.RemoveAt(0);
        if (!await Persist(db, state, doc)) return Results.Conflict(new ApiError(GameErrors.StateChanged));
        db.ProcessedGameRequests.Add(new ProcessedGameRequest { UserId = userId.Value, RequestId = requestId });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return Results.Conflict(new ApiError(GameErrors.AlreadyProcessed)); }
        await transaction.CommitAsync();
        return Results.Ok(CurrentSnapshot());
    }

    /// <summary>
    /// Writes a decoded state back when its version is unchanged (optimistic concurrency) and
    /// advances <paramref name="state"/> to match. False when another request saved first.
    /// </summary>
    private static async Task<bool> Persist(GameDb db, PlayerState state, StateDocument doc)
    {
        var inventory = JsonSerializer.Serialize(doc.Inventory);
        var chests = JsonSerializer.Serialize(doc.Chests);
        var recent = JsonSerializer.Serialize(doc.RecentRequests);
        var shipping = JsonSerializer.Serialize(doc.Shipping);
        var skills = JsonSerializer.Serialize(doc.SkillExperience);
        var progress = JsonSerializer.Serialize(doc.Progress);
        var version = state.Version;
        int changed = await db.PlayerStates.Where(s => s.UserId == doc.UserId && s.Version == version)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.Money, doc.Money)
                .SetProperty(s => s.TotalEarnings, doc.TotalEarnings)
                .SetProperty(s => s.RentDebt, doc.RentDebt)
                .SetProperty(s => s.TodayEarnings, doc.Daily.TodayEarnings)
                .SetProperty(s => s.TodayKey, doc.Daily.TodayKey)
                .SetProperty(s => s.PrevEarnings, doc.Daily.PrevEarnings)
                .SetProperty(s => s.PrevKey, doc.Daily.PrevKey)
                .SetProperty(s => s.BagSize, doc.BagSize)
                .SetProperty(s => s.InventoryJson, inventory)
                .SetProperty(s => s.ChestsJson, chests)
                .SetProperty(s => s.RecentRequestsJson, recent)
                .SetProperty(s => s.ShippingJson, shipping)
                .SetProperty(s => s.SkillsJson, skills)
                .SetProperty(s => s.ProgressJson, progress)
                .SetProperty(s => s.GameDay, doc.GameDay)
                .SetProperty(s => s.DeepestMineFloor, doc.DeepestMineFloor)
                .SetProperty(s => s.Version, version + 1));
        if (changed != 1) return false;
        if (doc.Ledger.Count > 0)
        {
            db.MoneyEntries.AddRange(doc.Ledger);
            doc.Ledger.Clear();
        }
        state.Money = doc.Money;
        state.TotalEarnings = doc.TotalEarnings;
        state.RentDebt = doc.RentDebt;
        state.TodayEarnings = doc.Daily.TodayEarnings;
        state.TodayKey = doc.Daily.TodayKey;
        state.PrevEarnings = doc.Daily.PrevEarnings;
        state.PrevKey = doc.Daily.PrevKey;
        state.BagSize = doc.BagSize;
        state.InventoryJson = inventory;
        state.ChestsJson = chests;
        state.ShippingJson = shipping;
        state.SkillsJson = skills;
        state.ProgressJson = progress;
        state.GameDay = doc.GameDay;
        state.DeepestMineFloor = doc.DeepestMineFloor;
        state.Version = version + 1;
        return true;
    }

    private static bool CanAdd(List<StackEntry> stacks, string itemId, int amount, int max, int size)
    {
        long room = stacks.Where(s => s.ItemId == itemId).Sum(s => Math.Max(0, max - s.Amount));
        room += (long)(size - stacks.Count) * max;
        return room >= amount;
    }

    private static readonly string[] TrashCanIds =
        { "tool_CopperTrashCan", "tool_SteelTrashCan", "tool_GoldTrashCan", "tool_IridiumTrashCan" };

    private static bool TakeItems(List<StackEntry> inventory, string id, int amount)
    {
        var stacks = inventory.Where(stack => stack.ItemId == id).ToArray();
        if (stacks.Sum(stack => stack.Amount) < amount) return false;
        foreach (var stack in stacks)
        {
            int taken = Math.Min(amount, stack.Amount);
            stack.Amount -= taken;
            amount -= taken;
            if (stack.Amount == 0) inventory.Remove(stack);
            if (amount == 0) break;
        }
        return true;
    }

    /// <summary>Farmer.removeItemsFromInventory: takes <paramref name="amount"/> of an item in any quality, bag order.</summary>
    private static bool TakeAnyQuality(List<StackEntry> inventory, string baseId, int amount)
    {
        var stacks = inventory.Where(stack => RecipeIngredients.BaseId(stack.ItemId) == baseId)
            .OrderBy(stack => stack.Slot).ToArray();
        if (stacks.Sum(stack => stack.Amount) < amount) return false;
        foreach (var stack in stacks)
        {
            int taken = Math.Min(amount, stack.Amount);
            stack.Amount -= taken;
            amount -= taken;
            if (stack.Amount == 0) inventory.Remove(stack);
            if (amount == 0) break;
        }
        return true;
    }

    private static void Add(List<StackEntry> stacks, string itemId, int amount, int max, int size)
    {
        foreach (var stack in stacks.Where(s => s.ItemId == itemId && s.Amount < max))
        {
            int put = Math.Min(amount, max - stack.Amount);
            stack.Amount += put;
            amount -= put;
            if (amount == 0) return;
        }
        for (int slot = 0; slot < size && amount > 0; slot++)
        {
            if (stacks.Any(s => s.Slot == slot)) continue;
            int put = Math.Min(amount, max);
            stacks.Add(new StackEntry { Slot = slot, ItemId = itemId, Amount = put });
            amount -= put;
        }
    }

    internal static async Task<PlayerState> Load(GameDb db, Guid userId)
    {
        var state = await db.PlayerStates.AsNoTracking().SingleOrDefaultAsync(s => s.UserId == userId);
        if (state != null) return state;
        bool hasOpening = await db.Farmers.AnyAsync(farmer => farmer.UserId == userId && farmer.IntroMode != 0);
        state = new PlayerState
        {
            UserId = userId,
            InventoryJson = hasOpening ? NewFarmerInventory : JsonSerializer.Serialize(StarterInventory())
        };
        db.PlayerStates.Add(state);
        try { await db.SaveChangesAsync(); return state; }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return await db.PlayerStates.AsNoTracking().SingleAsync(s => s.UserId == userId);
        }
    }

    internal static async Task InitializeNewFarmerInventory(GameDb db, Guid userId)
    {
        await Load(db, userId);
        // The state endpoint can have created a preview inventory before the account had a farmer.
        await db.PlayerStates.Where(state => state.UserId == userId &&
                (state.InventoryJson != NewFarmerInventory || state.BagSize != 12))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(state => state.InventoryJson, NewFarmerInventory)
                .SetProperty(state => state.BagSize, 12)
                .SetProperty(state => state.Version, state => state.Version + 1));
    }

    private static readonly string NewFarmerInventory = JsonSerializer.Serialize(StarterTools());

    private static List<StackEntry> StarterTools() => new()
    {
        new() { Slot = 0, ItemId = "axe", Amount = 1 },
        new() { Slot = 1, ItemId = "hoe", Amount = 1 },
        new() { Slot = 2, ItemId = "watering_can", Amount = 1 },
        new() { Slot = 3, ItemId = "pickaxe", Amount = 1 },
        new() { Slot = 4, ItemId = "scythe", Amount = 1 }
    };

    private static List<StackEntry> StarterInventory() =>
    [
        ..StarterTools(),
        new() { Slot = 6, ItemId = "seeds_parsnip", Amount = 20 },
        new() { Slot = 7, ItemId = "seeds_potato", Amount = 20 },
        new() { Slot = 8, ItemId = "seeds_green_bean", Amount = 20 },
        new() { Slot = 9, ItemId = "mixed_seeds", Amount = 12 },
        new() { Slot = 10, ItemId = "seeds_cauliflower", Amount = 20 },
        new() { Slot = 11, ItemId = "wood", Amount = 100 }
    ];

    private static StateDocument Decode(PlayerState state)
    {
        var inventory = JsonSerializer.Deserialize<List<StackEntry>>(state.InventoryJson) ?? new();
        // The old schema allowed all 36 slots. Keep any occupied legacy slots
        // visible when migrating an existing player's save.
        int occupiedTier = inventory.Any(s => s.Slot >= 24) ? 36 :
            inventory.Any(s => s.Slot >= 12) ? 24 : 12;
        var document = new StateDocument(state.Money)
        {
            UserId = state.UserId,
            SessionJson = state.SessionJson ?? "",
            TotalEarnings = state.TotalEarnings,
            RentDebt = state.RentDebt,
            Daily = new DailyEarnings
            {
                TodayEarnings = state.TodayEarnings, TodayKey = state.TodayKey ?? "",
                PrevEarnings = state.PrevEarnings, PrevKey = state.PrevKey ?? ""
            },
            BagSize = Math.Clamp(Math.Max(state.BagSize, occupiedTier), 12, MaxBagSize),
            Inventory = inventory,
            Chests = JsonSerializer.Deserialize<List<ChestEntry>>(state.ChestsJson) ?? new(),
            Shipping = JsonSerializer.Deserialize<List<ShippingEntry>>(state.ShippingJson) ?? new(),
            SkillExperience = NormalizeSkills(JsonSerializer.Deserialize<int[]>(state.SkillsJson)),
            Progress = SyncAdminWeather(state.UserId, PlayerProgress.FromJson(state.ProgressJson)),
            GameDay = Math.Max(1, state.GameDay),
            DeepestMineFloor = state.DeepestMineFloor,
            RecentRequests = JsonSerializer.Deserialize<List<Guid>>(state.RecentRequestsJson) ?? new()
        };
        SaveMigrations.Apply(document.Progress);
        // The farm map's grass joins the server's grass once (saved with the next change).
        AdoptMarkerGrass(document);
        AdoptArtifactSpots(document);
        GameProgression.AddMissedProfessionChoices(document.SkillExperience, document.Progress);
        AdoptStoryQuests(document);
        AdoptStoneJunimo(document);
        return document;
    }

    private static GameSnapshot Snapshot(StateDocument doc, int version, IItemCatalog catalog, int? farmTileLimit = null)
    {
        GameProgression.Evaluate(doc.Progress, doc.TotalEarnings, HouseLevel(doc, doc.GameDay));
        return new(doc.Money, doc.BagSize, version, doc.Inventory, doc.Chests,
            doc.Shipping, doc.GameDay, doc.SkillExperience, doc.TotalEarnings, doc.RentDebt,
            doc.SkillExperience.Select(GameProgression.LevelFromExperience).ToArray(),
            doc.Progress.Achievements.OrderBy(id => id).ToArray(),
            CollectionCounts(doc.Progress.BasicShipped), CollectionCounts(doc.Progress.FishCaught),
            doc.Progress.HouseUpgradeDay, doc.Progress.ToolUpgrade,
            doc.Progress.ClaimedMineChests.OrderBy(floor => floor).ToArray(),
            DailyEventSnapshot(doc), BuildMilestoneStatus(doc), doc.GeodeReward,
            doc.Progress.NaturalResources.Values.ToArray(), doc.DeepestMineFloor,
            new FarmWeatherForecast(WeatherOnDay(doc.UserId, doc.GameDay),
                WeatherForDay(doc.UserId, doc.GameDay == int.MaxValue ? doc.GameDay : doc.GameDay + 1)))
        {
            FarmTileLimit = farmTileLimit,
            Rules = GameRules.Current,
            GiftReaction = doc.GiftReaction,
            KeepsakeOffer = doc.KeepsakeOffer,
            Dialogue = DialogueStatusFor(doc),
            GrandpaKeepsakes = doc.Progress.GrandpaKeepsakes.OrderBy(npc => npc, StringComparer.Ordinal).ToArray(),
            GrandpaKeepsakesRequired = GrandpaSecret.Required(doc.Progress),
            GrandpaEnding = doc.Progress.GrandpaEnding,
            StardropsEaten = doc.Progress.StardropsEaten,
            HouseLevel = HouseLevel(doc, doc.GameDay),
            FairyVisit = doc.Progress.LastFairyVisit,
            NightEvent = doc.Progress.LastNightEvent,
            FarmEvent = doc.Progress.Secrets?.LastFarmEvent,
            TrashFind = doc.Progress.Secrets?.LastTrash,
            TrashBear = doc.Progress.Secrets?.TrashBear ?? 0,
            TrashBearWants = TrashBearItem(doc, catalog),
            TrashChecked = doc.Progress.Secrets?.TrashDay == doc.GameDay ? doc.Progress.Secrets.TrashMask : 0,
            SecretFlags = new[] { GalaxySwordFlag, CannoliFlag, CapsuleBrokenFlag }.Where(doc.Progress.Milestones.Seen.Contains).ToArray(),
            EmoteFavorites = FarmerEmotes.FavoritesOf(doc.Progress),
            FishingTreasure = doc.FishingTreasure,
            FishCatch = doc.FishCatch,
            HarvestDoubled = doc.HarvestDoubled,
            QuestTurnIn = doc.QuestTurnIn,
            MuseumDonations = doc.Progress.MuseumDonations.ToArray(),
            MuseumRewardsPending = PendingMuseumRewards(doc.Progress).Select(reward => reward.Key).ToArray(),
            MuseumRewards = MuseumRewardStatuses(doc.Progress, catalog),
            MuseumQuest = MuseumQuestOf(doc),
            MuseumPlacements = MuseumLayout(doc.Progress)
                .Select(entry => new MuseumPlacement(entry.Key, MuseumTables[entry.Value].X, MuseumTables[entry.Value].Y)).ToArray(),
            ArtifactsFound = doc.Progress.ArtifactsFound.Order().ToArray(),
            MineralsFound = doc.Progress.MineralsFound.Order().ToArray(),
            PiecesFound = doc.Progress.PiecesFound.Select(pair => new CollectionCount(pair.Key.ToString(), pair.Value)).ToArray(),
            FishSizes = CollectionCounts(doc.Progress.FishSizes),
            LostBooksFound = doc.Progress.LostBooksFound,
            Quests = QuestStatusFor(doc, catalog),
            Orders = OrderStatusFor(doc, catalog),
            SecretNotes = doc.Progress.SecretNotesSeen.Order().ToArray(),
            LetterGift = doc.LetterGift,
            FishingRod = FishingRodStatus.Of(doc.Progress.FishingRod),
            SlingshotAmmo = doc.Progress.SlingshotAmmo,
            LoadableAmmo = doc.Inventory.Select(stack => stack.ItemId).Distinct()
                .Where(id => IsSlingshotAmmo(id, catalog)).ToArray(),
            Equipment = doc.Progress.Equipment,
            DailyLuck = LuckOf(doc),
            LightningStrikes = StrikesOfToday(doc),
            Train = TrainOf(doc.UserId, doc.GameDay),
            SongIndex = SongOnDay(doc.UserId, doc.GameDay),
            // Robin's blueprints and recipes given as rewards (the museum's Ancient Seeds).
            LearnedShopRecipes = RobinRecipes.Where(recipe => KnowsRobinRecipe(doc.Progress, recipe.Name)).Select(recipe => recipe.Name)
                .Concat(doc.Progress.LearnedShopRecipes.Where(name => RobinRecipes.All(recipe => recipe.Name != name)))
                .ToArray(),
            RanchHomes = RanchHomeStatuses(doc),
            LandAreas = LandAreaStatuses(doc),
            Horse = HorseStatusFor(doc),
            FishPonds = FishPondStatuses(doc, catalog),
            FullCrabPondPending = FullCrabPondPending(doc),
            Cooking = CookingStatusFor(doc),
            Crafting = CraftingStatusFor(doc),
            RanchAnimals = doc.Progress.RanchAnimals.ToArray(),
            PendingBirth = doc.Progress.PendingBirth,
            RanchProducts = doc.Progress.RanchProducts.ToArray(),
            PiecesOfHay = doc.Progress.PiecesOfHay,
            PlacedObjects = doc.Progress.PlacedObjects.ToArray(),
            FarmDebris = doc.Progress.FarmDebris.ToArray(),
            WeedsDestroyedDay = doc.Progress.WeedsDestroyedDay,
            FruitTreeWarning = doc.Progress.FruitTreeWarning,
            FruitTrees = doc.Progress.FruitTrees.ToArray(),
            FruitTreeDrops = doc.Progress.FruitTreeDrops.ToArray(),
            FarmPests = FarmPestSnapshot(doc),
            TrashCanLevel = doc.Progress.TrashCanLevel,
            ItemsLostLastDeath = doc.Progress.ItemsLostLastDeath.ToArray(),
            RecoveredItem = doc.Progress.RecoveredItem,
            Professions = doc.Progress.Professions.OrderBy(id => id).ToArray(),
            NewLevels = doc.Progress.NewLevels.ToArray(),
            ForagePicked = doc.Progress.ForagePicked.Where(key => key.StartsWith(doc.GameDay + "/", StringComparison.Ordinal)).ToArray(),
            ArtifactSpots = doc.Progress.ArtifactSpots.ToArray(),
            GroundHoed = doc.Progress.GroundHoed.Where(key => key.StartsWith(doc.GameDay + "/", StringComparison.Ordinal)).ToArray(),
            MineFinds = doc.MineFinds,
            MinePlatformBarrels = doc.Progress.MinePlatformBarrels.OrderBy(pair => pair.Key)
                .Select(pair => new MinePlatformCount(pair.Key, pair.Value)).ToArray(),
            MonstersKilled = doc.Progress.MonstersKilled.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new MonsterKillCount(pair.Key, pair.Value)).ToArray(),
            RentCharge = doc.Progress.LastRentCharge?.Day == doc.GameDay ? doc.Progress.LastRentCharge : null,
            PassOutLetters = doc.Progress.PassOutLetters.ToArray(),
            PassOutCharge = doc.Progress.LastPassOutCharge?.Day == doc.GameDay ? doc.Progress.LastPassOutCharge : null,
            Bundles = BundleStatusFor(doc),
            HayCapacity = HayCapacity(doc),
            GuildResale = doc.Inventory.Select(stack => stack.ItemId).Distinct(StringComparer.Ordinal)
                .Where(IsGuildGear).Select(id => new ShopOffer(id, catalog.TryGet(id, out var item) ? GuildResalePrice(item) : 0))
                .Where(offer => offer.Price > 0).ToArray(),
            BagPrices = BagPrices(doc, catalog),
            DaySummary = doc.Progress.LastDaySummary,
            ShippableItems = doc.Inventory.Select(stack => stack.ItemId).Distinct(StringComparer.Ordinal)
                .Where(id => catalog.TryGet(id, out var item) && item.CanShip).ToArray(),
            LastShipped = LastShipped(doc)
        };
    }

    private static int WeatherForDay(Guid userId, int day) =>
        AdminWeather.TryGetValue((userId, day), out int weather) ? weather :
        DailyEvents.FarmWeather.ForDay(day, userId, EventCalendar.Value);

    /// <summary>
    /// The weather a day really has. Game1.newDayAfterFade clears isLightning only on a day without rain, so a day
    /// forecast as rain (the TV too) is another storm when the day before was one.
    /// </summary>
    private static int WeatherOnDay(Guid userId, int day)
    {
        int weather = WeatherForDay(userId, day), before = weather;
        if (weather != DailyEvents.FarmWeather.Rain || AdminWeather.ContainsKey((userId, day))) return weather;
        while (before == DailyEvents.FarmWeather.Rain && day > 1) before = WeatherForDay(userId, --day);
        return before == DailyEvents.FarmWeather.Storm ? before : weather;
    }

    /// <summary>
    /// Game1.currentSongIndex: the first song on day 1 of a season, then the next of the three every dry day.
    /// </summary>
    private static int SongOnDay(Guid userId, int day)
    {
        int song = 1;
        for (int earlier = day - new DailyEvents.FarmDate(day).DayOfSeason + 2; earlier <= day; earlier++)
            if (!DailyEvents.FarmWeather.IsRain(WeatherForDay(userId, earlier))) song = song % 3 + 1;
        return song;
    }

    private static CollectionCount[] CollectionCounts(Dictionary<string, int> counts) =>
        counts.Select(pair => new CollectionCount(pair.Key, pair.Value)).ToArray();

    private static int[] NormalizeSkills(int[]? values)
    {
        var result = new int[5];
        if (values != null)
            for (int i = 0; i < Math.Min(result.Length, values.Length); i++)
                result[i] = Math.Max(0, values[i]);
        return result;
    }

    private static async Task HydrateLegacyProgress(GameDb db, StateDocument doc)
    {
        await HydrateCopperHistory(db, doc);
        doc.Lands = await HeldLands(db, doc.UserId);
        if (doc.Progress.LegacyHydrated) return;
        var friendships = await db.NpcFriendships.AsNoTracking()
            .Where(f => f.UserId == doc.UserId)
            .Select(f => new { f.NpcName, f.Points }).ToListAsync();
        foreach (var friend in friendships)
            doc.Progress.FriendshipPoints[friend.NpcName] = Math.Max(
                doc.Progress.FriendshipPoints.GetValueOrDefault(friend.NpcName), friend.Points);
        var fish = await db.FishingAttempts.AsNoTracking()
            .Where(f => f.UserId == doc.UserId && f.ClaimedUtc != null)
            .GroupBy(f => f.FishItemId)
            .Select(group => new { ItemId = group.Key, Count = group.Count() }).ToListAsync();
        foreach (var entry in fish)
        {
            string id = entry.ItemId.StartsWith("fish_", StringComparison.Ordinal)
                ? entry.ItemId[5..] : entry.ItemId;
            doc.Progress.FishCaught[id] = Math.Max(doc.Progress.FishCaught.GetValueOrDefault(id), entry.Count);
        }
        doc.Progress.LegacyHydrated = true;
    }

    /// <summary>
    /// Gold the farmer earned (shipping, selling, quest rewards): counts toward the lifetime total and
    /// toward today's (Vietnam day) leaderboard score.
    /// </summary>
    private static void Earn(StateDocument doc, long amount)
    {
        if (amount <= 0) return;
        doc.TotalEarnings = Math.Min(long.MaxValue - amount, doc.TotalEarnings) + amount;
        doc.Daily.Add(amount, DailyEarnings.Today());
    }

    /// <summary>Undoes earnings (buying one's own sale back): lifetime and today's score, never below 0.</summary>
    private static void Unearn(StateDocument doc, long amount)
    {
        if (amount <= 0) return;
        doc.TotalEarnings = Math.Max(0, doc.TotalEarnings - amount);
        doc.Daily.Deduct(amount, DailyEarnings.Today());
    }

    private static void GainExperience(StateDocument doc, int skill, int amount)
    {
        GameProgression.AddExperience(doc.SkillExperience, doc.Progress.NewLevels, skill, amount);
    }

    /// <summary>The skill level whose crafting and cooking recipes the farmer knows (see RecipeSkillLevel).</summary>
    private static int RecipeSkillLevel(StateDocument doc, int skill) =>
        GameProgression.RecipeSkillLevel(doc.SkillExperience, doc.Progress.NewLevels, skill);

    private sealed class StateDocument
    {
        public Guid UserId;
        /// <summary>The farmer's gold. Every change goes through Gain, Spend or Adjust, which keep the ledger.</summary>
        public long Money { get; private set; }
        /// <summary>This request's changes of gold, saved with it.</summary>
        public readonly List<MoneyEntry> Ledger = new();
        /// <summary>The day the ledger writes under while a night is settled (0: today).</summary>
        public int LedgerDay;
        /// <summary>The play session saved last (map, clock); read only here.</summary>
        public string SessionJson = "";

        public StateDocument(long money) => Money = money;

        /// <summary>Gold in, up to the limit; what is over it is lost. Returns what came in.</summary>
        public long Gain(long amount, string reason)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            return Book(Math.Clamp(MoneyLimit - Money, 0, amount), reason);
        }

        /// <summary>Gold out. Callers check first that there is enough: without it the whole request fails.</summary>
        public void Spend(long amount, string reason)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (amount > Money) throw new InvalidOperationException($"Không đủ tiền cho '{reason}': có {Money}, cần {amount}.");
            Book(-amount, reason);
        }

        /// <summary>Gold either way, held between nothing and the limit (admin tools).</summary>
        public void Adjust(long amount, string reason) =>
            Book(Math.Clamp(Math.Clamp(amount, -MoneyLimit, MoneyLimit) + Money, 0, MoneyLimit) - Money, reason);

        private long Book(long change, string reason)
        {
            if (change == 0) return 0;
            Money += change;
            Ledger.Add(new MoneyEntry
            {
                UserId = UserId, GameDay = LedgerDay > 0 ? LedgerDay : GameDay, Utc = DateTime.UtcNow,
                Amount = change, Balance = Money, Reason = reason
            });
            return change;
        }

        public long TotalEarnings;
        public long RentDebt;
        public DailyEarnings Daily = new();
        public int BagSize = 12;
        public List<StackEntry> Inventory = new();
        public List<ChestEntry> Chests = new();
        public List<ShippingEntry> Shipping = new();
        public int GameDay = 1;
        public int DeepestMineFloor;
        public int[] SkillExperience = new int[5];
        public PlayerProgress Progress = new();
        /// <summary>The land areas the farmer holds (TvLandHoldings); read only here.</summary>
        public List<HeldLand> Lands = new();
        public GeodeReward? GeodeReward;
        /// <summary>Set by the gift request only; never saved.</summary>
        public GiftReaction? GiftReaction;
        /// <summary>Set by the talk request that hands grandpa's keepsake over; never saved.</summary>
        public KeepsakeOffer? KeepsakeOffer;
        /// <summary>The object a villager handed over in this request's line.</summary>
        public string? DialogueGift;
        /// <summary>Set by the fishing treasure request only; never saved.</summary>
        public FishingTreasureResult? FishingTreasure;
        /// <summary>Set by the fish catch request only; never saved.</summary>
        public FishCatchResult? FishCatch;
        /// <summary>Set by the harvest request only (the luck roll doubled the crop); never saved.</summary>
        public bool? HarvestDoubled;
        /// <summary>Set by the quest turn-in request only; never saved.</summary>
        public QuestTurnIn? QuestTurnIn;
        /// <summary>The thing a quest letter held, set by the request that opens it only; never saved.</summary>
        public StackEntry? LetterGift;
        /// <summary>Set by the mine barrel / dig / forage requests only; never saved.</summary>
        public ArtifactDigResult[]? MineFinds;
        public List<Guid> RecentRequests = new();
    }
}

public sealed class StackEntry
{
    public int Slot { get; set; }
    public string ItemId { get; set; } = "";
    public int Amount { get; set; }
}

public sealed class ChestEntry
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Location { get; set; } = "";
    public int TileX { get; set; }
    public int TileY { get; set; }
    /// <summary>Chest.playerChoiceColor as its place in the DiscreteColorPicker; 0 is bare wood.</summary>
    public int Color { get; set; }
    public List<StackEntry> Slots { get; set; } = new();
}

public record ShippingEntry(string ItemId, int Amount, int UnitPrice);
public record GeodeReward(string ItemId, int Amount);
/// <summary>Rent settled automatically on the morning of <paramref name="Day"/>.</summary>
/// <param name="Discount">Percent off this bill, won on a season board.</param>
public record RentCharge(int Day, long Billed, long Paid, long StillOwed, int Discount = 0);
public record FarmWeatherForecast(int Today, int Tomorrow);
public record GameSnapshot(long Money, int BagSize, int Version, List<StackEntry> Inventory,
    List<ChestEntry> Chests, List<ShippingEntry> Shipping, int GameDay, int[] SkillExperience,
    long TotalEarnings, long RentDebt, int[] SkillLevels, int[] Achievements,
    CollectionCount[] ItemsShipped, CollectionCount[] FishCaught, int HouseUpgradeDay, ToolUpgradeOrder? ToolUpgrade,
    int[] ClaimedMineChests, DailyEventStatus DailyEvents, MilestoneStatus Milestones, GeodeReward? GeodeReward = null,
    NaturalResourceState[]? NaturalResources = null, int DeepestMineFloor = 0, FarmWeatherForecast? Weather = null)
{
    public string[] ShippableItems { get; init; } = [];
    public BagPrice[] BagPrices { get; init; } = [];
    public DaySummary? DaySummary { get; init; }
    /// <summary>The day's length, the wait before sleeping and what resting gives (balance.json).</summary>
    public GameRules? Rules { get; init; }
    /// <summary>The stack the shipping bin's menu offers back (Farm.lastItemShipped).</summary>
    public ShippingEntry? LastShipped { get; init; }
    /// <summary>Weeds, stones, twigs, grass and wild trees spawned on the farm at the start of a month.</summary>
    public FarmDebrisState[] FarmDebris { get; init; } = [];
    public int WeedsDestroyedDay { get; init; }
    /// <summary>A fruit tree could not grow this morning (FruitTree_Warning).</summary>
    public FruitTreeWarning? FruitTreeWarning { get; init; }
    /// <summary>Stardrops eaten from the bag; each one is +34 maximum energy.</summary>
    public int StardropsEaten { get; init; }
    /// <summary>Farmer.houseUpgradeLevel today (0-3); HouseUpgradeDay is the day of the last order.</summary>
    public int HouseLevel { get; init; }
    /// <summary>The crop fairy's last night visit, shown to the farmer on that morning.</summary>
    public FairyVisitRecord? FairyVisit { get; init; }
    /// <summary>The night's Community Center repair, played before the farmer wakes that morning.</summary>
    public NightEventRecord? NightEvent { get; init; }
    /// <summary>The last random night event (fairy, witch, meteorite, owl, capsule), played before waking on its morning.</summary>
    public FarmEventRecord? FarmEvent { get; init; }
    /// <summary>The last trash can looked into, its find and who saw it.</summary>
    public TrashFind? TrashFind { get; init; }
    /// <summary>Things the Trash Bear has been given (4: "trashBearDone"), and what he wants today ("" when he is not in the forest).</summary>
    public int TrashBear { get; init; }
    public string TrashBearWants { get; init; } = "";
    /// <summary>Trash cans looked into today, one bit per can (Town.garbageChecked).</summary>
    public int TrashChecked { get; init; }
    /// <summary>One-time secrets already found: "galaxySword", "CF_Statue".</summary>
    public string[] SecretFlags { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PlayerSession? Session { get; init; }
    /// <summary>Farmer.millisecondsPlayed, for the list of saved games.</summary>
    public long PlayedMs { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public GiftReaction? GiftReaction { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public KeepsakeOffer? KeepsakeOffer { get; init; }
    public DialogueStatus Dialogue { get; init; } = new([], [], [], "");
    public string[] GrandpaKeepsakes { get; init; } = [];
    /// <summary>Farmer.GetEmoteFavorites: the emote menu's eight, in order.</summary>
    public string[] EmoteFavorites { get; init; } = [];
    public string[] GrandpaKeepsakesRequired { get; init; } = [];
    public string? GrandpaEnding { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FishingTreasureResult? FishingTreasure { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FishCatchResult? FishCatch { get; init; }
    /// <summary>Set on the harvest response: true when the luck roll doubled the crop ("dwoop").</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? HarvestDoubled { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public QuestTurnIn? QuestTurnIn { get; init; }
    /// <summary>Museum pieces donated (object indices), in the order given.</summary>
    public int[] MuseumDonations { get; init; } = [];
    /// <summary>Museum rewards earned and waiting at Gunther's counter.</summary>
    public string[] MuseumRewardsPending { get; init; } = [];
    /// <summary>The same rewards as Gunther's menu shows them, in order.</summary>
    public MuseumRewardStatus[] MuseumRewards { get; init; } = [];
    public MuseumQuestStatus? MuseumQuest { get; init; }
    /// <summary>The museum table each donated piece stands on.</summary>
    public MuseumPlacement[] MuseumPlacements { get; init; } = [];
    /// <summary>Artifacts and minerals the farmer has found (the collections page).</summary>
    public int[] ArtifactsFound { get; init; } = [];
    public int[] MineralsFound { get; init; } = [];
    /// <summary>How many of each museum piece were found, and the longest of each fish in inches (0: not known).</summary>
    public CollectionCount[] PiecesFound { get; init; } = [];
    public CollectionCount[] FishSizes { get; init; } = [];
    /// <summary>Lost books in the library (0-21): the first this many shelves can be read.</summary>
    public int LostBooksFound { get; init; }
    public QuestLogStatus? Quests { get; init; }
    public SpecialOrdersStatus? Orders { get; init; }
    /// <summary>The secret notes read (SecretNotes.cs).</summary>
    public int[] SecretNotes { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StackEntry? LetterGift { get; init; }
    public FishingRodStatus FishingRod { get; init; } = new(0, null, 0, null, 0);
    /// <summary>Đạn đang nạp trong chạc ná.</summary>
    public StackEntry? SlingshotAmmo { get; init; }
    /// <summary>Những món trong túi đồ nạp được vào chạc ná, để client không phải giữ lại quy tắc này.</summary>
    public string[] LoadableAmmo { get; init; } = [];
    public EquipmentState Equipment { get; init; } = new();
    /// <summary>Farmer.DailyLuck for today, decided by the server.</summary>
    public double DailyLuck { get; init; }
    /// <summary>Today's strikes, for the flashes and bolts the clients draw.</summary>
    public LightningStrike[] LightningStrikes { get; init; } = [];
    /// <summary>The train that comes through the Railroad today, or null.</summary>
    public TrainToday? Train { get; init; }
    /// <summary>Game1.currentSongIndex: which of the season's three songs plays today.</summary>
    public int SongIndex { get; init; }
    public RanchHomeStatus[] RanchHomes { get; init; } = [];
    /// <summary>The Stable's horse, or null without a finished stable.</summary>
    public HorseStatus? Horse { get; init; }
    /// <summary>Every Fish Pond on the farm (FishPonds.cs).</summary>
    public FishPondStatus[] FishPonds { get; init; } = [];
    /// <summary>Willy has his FullCrabPond line (and a Pearl) waiting for the farmer.</summary>
    public bool FullCrabPondPending { get; init; }
    public RanchAnimal[] RanchAnimals { get; init; } = [];
    /// <summary>A barn baby born overnight that still needs a name (QuestionEvent(2)).</summary>
    public RanchBirth? PendingBirth { get; init; }
    public RanchProduct[] RanchProducts { get; init; } = [];
    public int PiecesOfHay { get; init; }
    public PlacedObject[] PlacedObjects { get; init; } = [];
    public FruitTreeState[] FruitTrees { get; init; } = [];
    public FruitTreeDrop[] FruitTreeDrops { get; init; } = [];
    public FarmPestStatus? FarmPests { get; init; }
    public int TrashCanLevel { get; init; }
    /// <summary>Items lost at the last knockout; Marlon sells one of them back.</summary>
    public StackEntry[] ItemsLostLastDeath { get; init; } = [];
    public RecoveredItem? RecoveredItem { get; init; }
    public int[] Professions { get; init; } = [];
    /// <summary>Farmer.newLevels: the level-up screens the next night will show, in order.</summary>
    public PendingLevel[] NewLevels { get; init; } = [];
    public string[] ForagePicked { get; init; } = [];
    /// <summary>The artifact spots in the ground of every map.</summary>
    public ArtifactSpot[] ArtifactSpots { get; init; } = [];
    /// <summary>Ground hoed off the farm today: "day/location/x/y".</summary>
    public string[] GroundHoed { get; init; } = [];
    /// <summary>What the mine barrel or hoed mine tile of this request gave.</summary>
    public ArtifactDigResult[]? MineFinds { get; init; }
    /// <summary>The barrels left on each floor's platforms (permanentMineChanges).</summary>
    public MinePlatformCount[] MinePlatformBarrels { get; init; } = [];
    /// <summary>Stats.specificMonstersKilled, for the Adventurer's Guild slayer goals.</summary>
    public MonsterKillCount[] MonstersKilled { get; init; } = [];
    public RentCharge? RentCharge { get; init; }
    public PassOutCharge? PassOutCharge { get; init; }
    public PassOutLetter[] PassOutLetters { get; init; } = [];
    public CommunityBundleStatus? Bundles { get; init; }
    public int HayCapacity { get; init; }
    public ShopOffer[] GuildResale { get; init; } = [];
    public string[] LearnedShopRecipes { get; init; } = [];
    /// <summary>The kitchen: known recipes, dishes cooked, the fridge and today's Queen of Sauce recipe.</summary>
    public CookingStatus? Cooking { get; init; }
    /// <summary>Crafting recipes known, how many of each were made, and the item on the cursor (Crafting.cs).</summary>
    public CraftingStatus? Crafting { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? FarmTileLimit { get; init; }
    public LandAreaDto[] LandAreas { get; init; } = [];
}
public record MineTreasureRequest(Guid RequestId, int Floor);
public record CollectionCount(string ItemId, int Amount);
public record CreateChestRequest(Guid RequestId, string? Name, string? Location, int TileX, int TileY);
public record PlaceChestRequest(Guid RequestId, string? Location, int TileX, int TileY);
public record TransferRequest(Guid RequestId, string? SourceChestId, int SourceSlot, string? TargetChestId,
    int TargetSlot, int Amount);
public record SwapSlotsRequest(Guid RequestId, int FromSlot, int ToSlot);
public record DiscardItemRequest(Guid RequestId, int Slot, string? ItemId);
public record CollectResourceRequest(Guid RequestId, string? Location, int TileX, int TileY,
    string? ItemId, int Amount, int Visit = 0);
public record PlantFarmCropRequest(Guid RequestId, int TileX, int TileY, int SeedSlot, string? SeedItemId);
public record HarvestFarmCropRequest(Guid RequestId, int TileX, int TileY);
public record FarmCropDto(int TileX, int TileY, string SeedItemId, string HarvestItemId,
    DateTime ReadyUtc, int RegrowDays, int ReadyGameDay, bool HasHarvested,
    int DaysToGrow, int GrowthDays, int RegrowDaysLeft, bool IsWatered, bool IsDead = false);
public record FarmCropListResponse(FarmCropDto[] Crops, FarmSoilDto[] Soil);
public record WaterFarmCropRequest(Guid RequestId, int TileX, int TileY);
public record NpcGiftRequest(Guid RequestId, string? NpcName, int Slot, string? ItemId);
public record NpcFriendshipDto(string NpcName, int Points, int LastGiftDay, int GiftsThisWeek,
    bool TalkedToday = false, bool Dating = false, int BirthdaySeason = -1, int BirthdayDay = 0, NpcGiftLogDto[]? Gifts = null);
/// <summary>An object the villager was given: its index, its category and its GiftTaste.</summary>
public record NpcGiftLogDto(int Item, int Category, int Taste);
public record NpcFriendshipListResponse(NpcFriendshipDto[] Friends);
public record BuyRequest(Guid RequestId, string? ItemId, int Amount, string? Shop = null, bool FromShelf = false,
    string? Visit = null, bool BuyBack = false);
/// <summary>A shop line; Stock is how many are left (-1: unlimited).</summary>
public record ShopOffer(string ItemId, int Price, int Stock = -1, string? TradeItem = null, int TradeAmount = 0,
    bool Shelf = false, bool BuyBack = false);
/// <summary>Stock, what the shop buys from the farmer's bag and at what price, or why it is shut today.</summary>
public record ShopOfferList(ShopOffer[] Offers, ShopSale[]? Buys = null, string? Closed = null);
public record BackpackRequest(Guid RequestId);
public record ShiftToolbarRequest(Guid RequestId, bool Right);
public record SellRequest(Guid RequestId, int Slot, string? ItemId, int Amount, string? Shop = null,
    string? Visit = null, bool Single = false);
/// <param name="PassedOutAt">Where the farmer passed out at 2 AM, or null when they went to bed.</param>
/// <param name="DayMs">The day's clock at bedtime (<see cref="DayClock"/>).</param>
/// <param name="Run">The start of the game the clock ran in, as sent with the play session.</param>
/// <param name="SkipDayLock">Admins only: end the day before its ten minutes are played.</param>
public record AdvanceDayRequest(Guid RequestId, int Day, string? PassedOutAt = null, int BedTime = 0, long DayMs = 0,
    Guid Run = default, bool SkipDayLock = false);

/// <summary>What the server keeps of a saved session: the client puts its clock right by it.</summary>
public sealed record SessionSaved(long DayMs, int RestEnergy);

public sealed record PlayerSession(int Day, string Location, float X, float Y, float FacingX, float FacingY,
    int Time, int Stamina, int Health, bool Exhausted = false)
{
    // The client saves every 30 seconds; a longer gap was spent away from the game.
    private static readonly TimeSpan LongestGap = TimeSpan.FromSeconds(45);

    /// <summary>Farmer.millisecondsPlayed and when it was last counted: the server's own, never the client's.</summary>
    public long PlayedMs { get; init; }
    public DateTime? SavedUtc { get; init; }

    /// <summary>Real milliseconds of the day played (<see cref="DayClock"/>); null in saves from before it.</summary>
    public long? DayMs { get; init; }
    /// <summary>One start of the game: the clock does not run between two of them.</summary>
    public Guid Run { get; init; }
    /// <summary>Energy already gained today by lying in bed.</summary>
    public int RestEnergy { get; init; }
    internal long ClockMs => DayMs ?? DayClock.MsAt(Time);

    internal PlayerSession CountPlayed(string? savedJson, DateTime now)
    {
        var saved = Parse(savedJson);
        TimeSpan gap = now - (saved?.SavedUtc ?? now);
        long played = saved?.PlayedMs ?? 0;
        if (gap > TimeSpan.Zero && gap <= LongestGap) played += (long)gap.TotalMilliseconds;
        return this with { PlayedMs = played, SavedUtc = now };
    }

    internal string? Validate(int gameDay)
    {
        if (Day != gameDay) return "Ngày trong game chưa đồng bộ, hãy thử lại.";
        if (string.IsNullOrWhiteSpace(Location) || Location.Length > 64 ||
            !Location.All(c => char.IsLetterOrDigit(c) || c is '_' or '-'))
            return "Địa điểm không hợp lệ.";
        if (!float.IsFinite(X) || !float.IsFinite(Y) || MathF.Abs(X) > 10_000 || MathF.Abs(Y) > 10_000 ||
            !float.IsFinite(FacingX) || !float.IsFinite(FacingY))
            return "Vị trí không hợp lệ.";
        // 2600 (2 AM) is the last minute of the day, when the farmer passes out.
        if (Time is < 600 or > 2600 || Time % 100 >= 60) return "Giờ trong ngày không hợp lệ.";
        // The most a farmer can have: 270 energy with every Stardrop (508), and 100 health with
        // every combat level and profession bonus (155); a little room for food buffs. Energy goes
        // down to -16 while exhausted (Farmer.Stamina), and the farmer passes out at -15.
        if (Stamina is < -16 or > 560 || Health is < 0 or > 200) return "Năng lượng hoặc máu không hợp lệ.";
        return null;
    }

    // A session only resumes on the day it was saved; after sleeping the day starts in bed.
    internal static PlayerSession? ForDay(string? json, int gameDay) =>
        Parse(json) is { } session && session.Validate(gameDay) == null ? session : null;

    internal static PlayerSession? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<PlayerSession>(json); }
        catch (JsonException) { return null; }
    }
}
public record ConsumeFoodRequest(Guid RequestId, int Slot, string? ItemId);
