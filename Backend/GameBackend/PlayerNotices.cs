using Microsoft.EntityFrameworkCore;

/// <summary>A letter from the server about something that happened without the farmer: an auction won, a season's prize.</summary>
public sealed class PlayerNotice
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Body { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public DateTime? ReadUtc { get; set; }
}

public record PlayerNoticeDto(Guid Id, string Body);
public record PlayerNoticeList(PlayerNoticeDto[] Notices);
public record ReadNoticesRequest(Guid[]? Ids);

public static class PlayerNotices
{
    private const int Most = 20;

    public static async Task EnsureTable(GameDb db)
    {
        await db.Database.ExecuteSqlRawAsync(db.Database.IsNpgsql()
            ? """CREATE TABLE IF NOT EXISTS "PlayerNotices" ("Id" uuid NOT NULL PRIMARY KEY, "UserId" uuid NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Body" text NOT NULL, "CreatedUtc" timestamp with time zone NOT NULL, "ReadUtc" timestamp with time zone NULL)"""
            : """CREATE TABLE IF NOT EXISTS "PlayerNotices" ("Id" TEXT NOT NULL PRIMARY KEY, "UserId" TEXT NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE, "Body" TEXT NOT NULL, "CreatedUtc" TEXT NOT NULL, "ReadUtc" TEXT NULL)""");
        await db.Database.ExecuteSqlRawAsync("""CREATE INDEX IF NOT EXISTS "IX_PlayerNotices_UserId" ON "PlayerNotices" ("UserId")""");
    }

    /// <summary>Adds a letter to the caller's transaction; saved with its SaveChanges.</summary>
    public static void Add(GameDb db, Guid user, string body) => db.PlayerNotices.Add(new PlayerNotice
        { Id = Guid.NewGuid(), UserId = user, Body = body, CreatedUtc = DateTime.UtcNow });

    public static void MapPlayerNotices(this WebApplication app)
    {
        app.MapGet("/api/notices", async (HttpRequest request, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            return Results.Ok(new PlayerNoticeList(await db.PlayerNotices.AsNoTracking()
                .Where(notice => notice.UserId == userId && notice.ReadUtc == null).OrderBy(notice => notice.CreatedUtc).Take(Most)
                .Select(notice => new PlayerNoticeDto(notice.Id, notice.Body)).ToArrayAsync()));
        });
        app.MapPost("/api/notices/read", async (HttpRequest request, ReadNoticesRequest input, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId == null) return Results.Unauthorized();
            var ids = (input.Ids ?? []).Take(Most).ToArray();
            await db.PlayerNotices.Where(notice => notice.UserId == userId && notice.ReadUtc == null && ids.Contains(notice.Id))
                .ExecuteUpdateAsync(setters => setters.SetProperty(notice => notice.ReadUtc, DateTime.UtcNow));
            return Results.Ok();
        });
    }
}
