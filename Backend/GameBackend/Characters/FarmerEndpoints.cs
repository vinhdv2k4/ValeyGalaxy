/// <summary>
/// SRP: Maps the create-once PUT /api/farmer endpoint.
/// The first saved farmer belongs to the account for its lifetime.
/// </summary>
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Npgsql;

public static class FarmerEndpoints
{
    public static async Task EnsureFarmerColumns(GameDb db)
    {
        string[] columns = { "Accessory", "PetBreed", "HairColorRgb", "EyeColorRgb", "PantsColorRgb", "IntroMode", "NameKey" };
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Farmers" ADD COLUMN IF NOT EXISTS "Accessory" integer NOT NULL DEFAULT -1""");
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Farmers" ADD COLUMN IF NOT EXISTS "PetBreed" integer NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Farmers" ADD COLUMN IF NOT EXISTS "HairColorRgb" integer NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Farmers" ADD COLUMN IF NOT EXISTS "EyeColorRgb" integer NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Farmers" ADD COLUMN IF NOT EXISTS "PantsColorRgb" integer NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Farmers" ADD COLUMN IF NOT EXISTS "IntroMode" integer NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Farmers" ADD COLUMN IF NOT EXISTS "NameKey" text NULL""");
            await EnsureUniqueNames(db);
            return;
        }
        await db.Database.OpenConnectionAsync();
        try
        {
            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var command = db.Database.GetDbConnection().CreateCommand())
            {
                command.CommandText = "PRAGMA table_info(\"Farmers\")";
                using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync()) existing.Add(reader.GetString(1));
            }
            foreach (string column in columns)
                if (!existing.Contains(column))
                    await db.Database.ExecuteSqlRawAsync(column switch
                    {
                        "Accessory" => """ALTER TABLE "Farmers" ADD COLUMN "Accessory" INTEGER NOT NULL DEFAULT -1""",
                        "PetBreed" => """ALTER TABLE "Farmers" ADD COLUMN "PetBreed" INTEGER NOT NULL DEFAULT 0""",
                        "HairColorRgb" => """ALTER TABLE "Farmers" ADD COLUMN "HairColorRgb" INTEGER NOT NULL DEFAULT 0""",
                        "EyeColorRgb" => """ALTER TABLE "Farmers" ADD COLUMN "EyeColorRgb" INTEGER NOT NULL DEFAULT 0""",
                        "IntroMode" => """ALTER TABLE "Farmers" ADD COLUMN "IntroMode" INTEGER NOT NULL DEFAULT 0""",
                        "NameKey" => """ALTER TABLE "Farmers" ADD COLUMN "NameKey" TEXT NULL""",
                        _ => """ALTER TABLE "Farmers" ADD COLUMN "PantsColorRgb" INTEGER NOT NULL DEFAULT 0"""
                    });
        }
        finally { await db.Database.CloseConnectionAsync(); }
        await EnsureUniqueNames(db);
    }

    /// <summary>
    /// Gives farmers saved before names had to be unique their name key. When older farmers
    /// already share a name, the first keeps it and the rest stay unkeyed (they are not renamed),
    /// so the unique index can still be built; new farmers can never take any of those names.
    /// </summary>
    private static async Task EnsureUniqueNames(GameDb db)
    {
        var farmers = await db.Farmers.ToListAsync();
        var taken = new HashSet<string>(farmers.Where(f => f.NameKey != null).Select(f => f.NameKey!), StringComparer.Ordinal);
        foreach (var farmer in farmers.Where(f => f.NameKey == null).OrderBy(f => f.UserId))
        {
            string key = FarmerNames.Key(farmer.Name);
            if (key.Length > 0 && taken.Add(key)) farmer.NameKey = key;
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await db.Database.ExecuteSqlRawAsync(
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_Farmers_NameKey" ON "Farmers" ("NameKey")""");
    }

    public static void MapFarmer(this WebApplication app)
    {
        app.MapPut("/api/farmer", async (HttpRequest request, FarmerDto input, GameDb db) =>
        {
            var user = await AuthTokens.ResolveUser(request, db);
            if (user == null) return Results.Unauthorized();
            if (user.Farmer != null)
                return Results.Conflict(new ApiError(GameErrors.FarmerExists));

            if (!ValidName(input.Name, 24) || !ValidName(input.FarmName, 24) ||
                !ValidName(input.FavoriteThing, 32) ||
                !InRange(input.Gender, 2) || !(InRange(input.Hair, 56) || input.Hair is >= 100 and <= 117) || !InRange(input.Skin, 24) ||
                !InRange(input.Shirt, 304) || !InRange(input.Pants, 20) ||
                !InRange(input.Pet, 2) || !InRange(input.PetBreed, 3) ||
                input.Accessory < -1 || input.Accessory > 18 ||
                !InRange(input.HairColor, 6) || !InRange(input.EyeColor, 6) ||
                !ValidRgb(input.HairColorRgb) || !ValidRgb(input.EyeColorRgb) || !ValidRgb(input.PantsColorRgb) ||
                !InRange(input.IntroMode, 3))
                return Results.BadRequest(new ApiError("Thông tin nông dân không hợp lệ."));

            var farmer = new FarmerProfile { UserId = user.Id };
            farmer.CopyFrom(input);
            if (await FarmerNames.IsTaken(db, farmer.Name, user.Id))
                return Results.Conflict(new ApiError(FarmerNames.TakenMessage));
            await using var transaction = await db.BeginGameTransactionAsync();
            db.Farmers.Add(farmer);
            try
            {
                await db.SaveChangesAsync();
                if (farmer.IntroMode != 0)
                    await GameStateEndpoints.InitializeNewFarmerInventory(db, user.Id);
                await transaction.CommitAsync();
            }
            catch (DbUpdateException error) when (
                error.InnerException is SqliteException { SqliteErrorCode: 19 } ||
                error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                await transaction.RollbackAsync();
                db.ChangeTracker.Clear();
                // Another farmer took the same name a moment earlier...
                if (await FarmerNames.IsTaken(db, farmer.Name, user.Id))
                    return Results.Conflict(new ApiError(FarmerNames.TakenMessage));
                // ...or two sessions submitted this account's first profile at the same time.
                return Results.Conflict(new ApiError(GameErrors.FarmerExists));
            }
            return Results.Ok(farmer.ToDto());
        });
    }

    private static bool ValidName(string? value, int max) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= max && FarmerNames.IsSafeText(value);

    private static bool InRange(int value, int count) =>
        value >= 0 && value < count;
    private static bool ValidRgb(int value) => value == 0 || (value >= 0x1000000 && value <= 0x1ffffff);
}

/// <summary>
/// Farmer names are the public identity other players see (name tags, gifts, the TV leaderboard),
/// so each one is unique: compared ignoring case and extra spaces, but not accents ("Vinh" and
/// "Vĩnh" are different names).
/// </summary>
public static class FarmerNames
{
    public const string TakenMessage = "Tên nông dân này đã có người dùng. Hãy chọn tên khác.";
    /// <summary>Shown for a farmer who has no profile yet.</summary>
    public const string Fallback = "Nông dân";

    /// <summary>The name as stored and shown: trimmed, inner runs of spaces collapsed to one.</summary>
    public static string Clean(string? name) =>
        string.Join(' ', (name ?? "").Normalize(System.Text.NormalizationForm.FormC)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static string Key(string? name) => Clean(name).ToUpperInvariant();

    /// <summary>
    /// Text other players are shown (names, farm names, chat-style announcements): no control or
    /// invisible formatting characters (zero-width spaces, right-to-left overrides) that make one
    /// name look like another, and no angle brackets, which Unity UI reads as rich-text tags.
    /// </summary>
    public static bool IsSafeText(string? text) =>
        text != null && !text.Any(c => char.IsControl(c) || c is '<' or '>' ||
            char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.Surrogate
                or System.Globalization.UnicodeCategory.PrivateUse
                or System.Globalization.UnicodeCategory.OtherNotAssigned);

    public static string Display(FarmerProfile? farmer) =>
        farmer == null || string.IsNullOrWhiteSpace(farmer.Name) ? Fallback : farmer.Name;

    public static async Task<bool> IsTaken(GameDb db, string name, Guid exceptUserId)
    {
        string key = Key(name);
        return await db.Farmers.AsNoTracking().AnyAsync(f => f.NameKey == key && f.UserId != exceptUserId);
    }
}
