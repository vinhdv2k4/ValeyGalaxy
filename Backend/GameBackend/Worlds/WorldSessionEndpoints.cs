using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// World session broker: allows players to automatically connect upon logging in
/// without needing any manual room code entry, and synchronizes real-time positions
/// and appearances of all online players in the world.
/// </summary>
public static partial class WorldSessionEndpoints
{
    private static readonly object SyncLock = new();
    private static readonly ConcurrentDictionary<Guid, WorldPlayerPresence> ActivePlayers = new();
    private static readonly TimeSpan InactivityTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan HostHeartbeatTimeout = TimeSpan.FromSeconds(30);
    private static bool ExternalHostRegistered;

    private static bool ValidRing(string? ring) =>
        string.IsNullOrEmpty(ring) || ring.Length <= 16 && ring.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    public static bool IsPlayerNear(Guid userId, string location, int tileX, int tileY, float radius) =>
        IsPlayerNearPosition(userId, location, tileX + 0.5f, -tileY - 0.5f, radius);

    /// <summary>The map tile the farmer stands on (who.getTileLocation()), when they are on <paramref name="location"/>.</summary>
    public static bool TryGetPlayerTile(Guid userId, string location, out int tileX, out int tileY)
    {
        tileX = tileY = 0;
        if (!ActivePlayers.TryGetValue(userId, out var presence) ||
            presence.LastSeenUtc < DateTime.UtcNow.AddSeconds(-8) ||
            !string.Equals(presence.Location, location, StringComparison.Ordinal)) return false;
        tileX = (int)MathF.Floor(presence.X);
        tileY = (int)MathF.Floor(-presence.Y);
        return true;
    }

    /// <summary>The farmer's shown name from their presence, or null when they are not online.</summary>
    public static string? DisplayNameOf(Guid userId) =>
        ActivePlayers.TryGetValue(userId, out var presence) ? presence.Name : null;

    public static bool IsPlayerAtLocation(Guid userId, string location) =>
        ActivePlayers.TryGetValue(userId, out var presence) &&
        presence.LastSeenUtc >= DateTime.UtcNow.AddSeconds(-8) &&
        string.Equals(presence.Location, location, StringComparison.Ordinal);

    /// <summary>The map the farmer is on, or null without a fresh presence or during a cutscene.</summary>
    internal static string? LocationOf(Guid userId) =>
        ActivePlayers.TryGetValue(userId, out var presence) && !presence.InCutscene &&
        presence.LastSeenUtc >= DateTime.UtcNow.AddSeconds(-8) ? presence.Location : null;

    /// <summary>Farmers online on <paramref name="location"/> right now (Game1.numberOfPlayers at a festival).</summary>
    public static int PlayersAtLocation(string location) =>
        ActivePlayers.Values.Count(presence => presence.LastSeenUtc >= DateTime.UtcNow.AddSeconds(-8) &&
            string.Equals(presence.Location, location, StringComparison.Ordinal));

    public static bool IsPlayerNearPosition(Guid userId, string location, float x, float y, float radius)
    {
        if (!ActivePlayers.TryGetValue(userId, out var presence) ||
            presence.LastSeenUtc < DateTime.UtcNow.AddSeconds(-8) ||
            !string.Equals(presence.Location, location, StringComparison.Ordinal)) return false;
        float dx = presence.X - x;
        float dy = presence.Y - y;
        return dx * dx + dy * dy <= radius * radius;
    }

    private static WorldSessionInfo CurrentSession = new(
        IsActive: true,
        RelayJoinCode: null,
        ServerHost: "127.0.0.1",
        ServerPort: 7777,
        ServerName: "Thế giới Nông Trại Chung",
        MaxPlayers: 16,
        LastUpdatedUtc: DateTime.UtcNow
    );

    public static void MapWorldSession(this WebApplication app)
    {
        // ── Client: Tự động lấy thông tin kết nối máy chủ thế giới ─────────
        app.MapGet("/api/world/session", () =>
        {
            lock (SyncLock)
            {
                var isAlive = CurrentSession.IsActive &&
                    (!ExternalHostRegistered || DateTime.UtcNow - CurrentSession.LastUpdatedUtc <= HostHeartbeatTimeout);
                return Results.Ok(CurrentSession with { IsActive = isAlive });
            }
        });

        // ── Host/Server: Cập nhật thông tin phòng thế giới nếu dùng Relay hoặc Custom Host ────
        app.MapPost("/api/world/host-heartbeat", (HostHeartbeatRequest request, IConfiguration configuration) =>
        {
            var configuredSecret = configuration["WORLD_HOST_SECRET"];
            if (string.IsNullOrWhiteSpace(configuredSecret))
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            var expected = Encoding.UTF8.GetBytes(configuredSecret);
            var supplied = Encoding.UTF8.GetBytes(request.SecretKey ?? "");
            if (supplied.Length != expected.Length || !CryptographicOperations.FixedTimeEquals(supplied, expected))
            {
                return Results.Unauthorized();
            }

            lock (SyncLock)
            {
                CurrentSession = new WorldSessionInfo(
                    IsActive: request.IsActive,
                    RelayJoinCode: request.RelayJoinCode?.Trim(),
                    ServerHost: request.ServerHost?.Trim() ?? "127.0.0.1",
                    ServerPort: request.ServerPort > 0 ? request.ServerPort : 7777,
                    ServerName: string.IsNullOrWhiteSpace(request.ServerName) ? "Thế giới Nông Trại Chung" : request.ServerName.Trim(),
                    MaxPlayers: request.MaxPlayers > 0 ? request.MaxPlayers : 16,
                    LastUpdatedUtc: DateTime.UtcNow
                );
                ExternalHostRegistered = true;
            }

            return Results.Ok(new { status = "registered", timestamp = DateTime.UtcNow });
        });

        // ── Client: Đồng bộ vị trí, hướng nhìn, khu vực và ngoại hình thời gian thực ─────
        app.MapPost("/api/world/presence/sync", async (HttpRequest request, WorldPlayerSyncRequest payload, GameDb db) =>
        {
            var user = await AuthTokens.ResolveUser(request, db, readOnly: true);
            if (user == null) return Results.Unauthorized();

            var location = payload.Location?.Trim();
            if (string.IsNullOrWhiteSpace(location) || location.Length > 64 ||
                !location.All(c => char.IsLetterOrDigit(c) || c is '_' or '-') ||
                !float.IsFinite(payload.X) || !float.IsFinite(payload.Y) ||
                !float.IsFinite(payload.FacingX) || !float.IsFinite(payload.FacingY) ||
                MathF.Abs(payload.X) > 10_000 || MathF.Abs(payload.Y) > 10_000 ||
                !float.IsFinite(payload.ActionFacingX) || !float.IsFinite(payload.ActionFacingY) ||
                payload.ActionSeq < 0 ||
                (payload.HeldItemId is { } held && (held.Length > 80 || held.Any(char.IsControl))) ||
                (payload.ActionItemId is { } used && (used.Length > 80 || used.Any(char.IsControl))) ||
                (payload.HorseHat is { Length: > 0 } horseHat && (horseHat.Length > 16 || !horseHat.StartsWith("hat_", StringComparison.Ordinal))) ||
                payload.Hat is { Length: > 0 } hat && (hat.Length > 16 || !hat.StartsWith("hat_", StringComparison.Ordinal)) ||
                payload.Boots is { Length: > 0 } boots && (boots.Length > 24 || !boots.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')) ||
                !ValidRing(payload.LeftRing) || !ValidRing(payload.RightRing) ||
                payload.RodLevel is < 0 or > 3 ||
                payload.Pose is { Length: > 0 } pose && (pose.Length > 40 || !pose.All(c => char.IsAsciiLetterOrDigit(c) || c == '.')) ||
                !float.IsFinite(payload.PoseX) || !float.IsFinite(payload.PoseY) ||
                MathF.Abs(payload.PoseX) > 10_000 || MathF.Abs(payload.PoseY) > 10_000 ||
                payload.ActionName == FarmerEmotes.Action && !FarmerEmotes.Exists(payload.ActionItemId) ||
                (payload.ActionName is { } action && (action.Length > 32 || !action.All(char.IsLetter))))
                return Results.BadRequest(new ApiError("Vị trí trong thế giới không hợp lệ."));

            var now = DateTime.UtcNow;
            var playerPresence = new WorldPlayerPresence(
                UserId: user.Id,
                Username: user.Username,
                Name: FarmerNames.Display(user.Farmer),
                X: payload.X,
                Y: payload.Y,
                FacingX: payload.FacingX,
                FacingY: payload.FacingY,
                Location: location,
                Farmer: user.Farmer?.ToDto(),
                LastSeenUtc: now
            )
            {
                InCutscene = payload.InCutscene,
                // Farmer.CurrentTool / ActiveObject and the fireTool-style action counter: other
                // clients replay each new action once (NetEvent semantics).
                HeldItemId = string.IsNullOrEmpty(payload.HeldItemId) ? null : payload.HeldItemId,
                ActionSeq = payload.ActionSeq,
                ActionName = string.IsNullOrEmpty(payload.ActionName) ? null : payload.ActionName,
                ActionFacingX = payload.ActionFacingX,
                ActionFacingY = payload.ActionFacingY,
                ActionItemId = string.IsNullOrEmpty(payload.ActionItemId) ? null : payload.ActionItemId,
                // Farmer.mount: others draw the farmer on a horse (wearing its hat).
                Riding = payload.Riding,
                HorseHat = payload.Riding && !string.IsNullOrEmpty(payload.HorseHat) ? payload.HorseHat : null,
                Hat = string.IsNullOrEmpty(payload.Hat) ? null : payload.Hat,
                Boots = string.IsNullOrEmpty(payload.Boots) ? null : payload.Boots,
                LeftRing = string.IsNullOrEmpty(payload.LeftRing) ? null : payload.LeftRing,
                RightRing = string.IsNullOrEmpty(payload.RightRing) ? null : payload.RightRing,
                RodLevel = payload.RodLevel,
                Pose = string.IsNullOrEmpty(payload.Pose) ? null : payload.Pose,
                PoseX = payload.PoseX,
                PoseY = payload.PoseY,
                Walking = payload.Walking,
                Slowed = payload.Slowed
            };

            List<WorldPlayerPresence> otherPlayers;
            FarmerGiftView? incomingGift, outgoingGift;
            lock (SyncLock)
            {
                if (!CurrentSession.IsActive ||
                    (ExternalHostRegistered && now - CurrentSession.LastUpdatedUtc > HostHeartbeatTimeout))
                    return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

                // Admission and snapshot must be atomic so concurrent joins cannot exceed capacity.
                var cutoff = now - InactivityTimeout;
                foreach (var kvp in ActivePlayers)
                {
                    if (kvp.Value.LastSeenUtc < cutoff)
                        ActivePlayers.TryRemove(kvp.Key, out _);
                }

                if (!ActivePlayers.ContainsKey(user.Id) && ActivePlayers.Count >= CurrentSession.MaxPlayers)
                    return Results.Conflict(new ApiError("Thế giới đã đủ người chơi."));

                ActivePlayers[user.Id] = FarmerEmotes.Limit(playerPresence, ActivePlayers.GetValueOrDefault(user.Id));
                // Each farm and farm cave belongs to the signed-in farmer. Their
                // contents are private even though every client names them alike.
                otherPlayers = IsPrivateLocation(location) ? new List<WorldPlayerPresence>() :
                    // Cutscenes play for one farmer only: someone watching one is hidden from
                    // everyone else (their spot is still kept for position checks).
                    ActivePlayers.Values.Where(p => p.UserId != user.Id && !p.InCutscene &&
                        string.Equals(p.Location, location, StringComparison.OrdinalIgnoreCase)).ToList();
                (incomingGift, outgoingGift) = TakeGiftViews(user.Id, now);
            }

            // A place on a season board and a diamond season show on the name tag, own one included.
            var honours = await SeasonRanking.Honours(db);
            for (int index = 0; index < otherPlayers.Count; index++)
                if (honours.TryGetValue(otherPlayers[index].UserId, out var honour))
                    otherPlayers[index] = otherPlayers[index] with { Rank = honour.Rank, Title = honour.Title };
            var yours = honours.GetValueOrDefault(user.Id);

            return Results.Ok(new WorldSyncResponse(now, otherPlayers)
            {
                YourRank = yours?.Rank ?? 0,
                YourTitle = yours?.Title ?? "",
                IncomingGift = incomingGift,
                OutgoingGift = outgoingGift,
                Horses = IsPrivateLocation(location) ? [] : ParkedHorses.On(location, user.Id),
                Announcements = WorldAnnouncements.Recent()
            });
        });

        // ── Client: Báo rời game để xóa ngay lập tức clone của nhân vật khỏi thế giới ───
        app.MapPost("/api/world/presence/leave", async (HttpRequest request, GameDb db) =>
        {
            var userId = await AuthTokens.ResolveUserId(request, db);
            if (userId != null)
            {
                ActivePlayers.TryRemove(userId.Value, out _);
            }
            return Results.Ok(new { status = "left" });
        });

        app.MapFarmerGifts();
    }

    private static bool IsAnimalInterior(string location) =>
        location.StartsWith("Coop", StringComparison.OrdinalIgnoreCase) ||
        location.StartsWith("Barn", StringComparison.OrdinalIgnoreCase);

    private static bool IsPrivateLocation(string location) =>
        IsAnimalInterior(location) || LandSlots.IsLand(location) ||
        string.Equals(location, "Farm", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(location, "FarmHouse", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(location, "FarmCave", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(location, "Mine", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(location, "SkullCave", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(location, "SkullCaveAltar", StringComparison.OrdinalIgnoreCase) ||
        (int.TryParse(location, out var floor) && floor > 0);
}

public record WorldSessionInfo(
    bool IsActive,
    string? RelayJoinCode,
    string ServerHost,
    int ServerPort,
    string ServerName,
    int MaxPlayers,
    DateTime LastUpdatedUtc
);

public record HostHeartbeatRequest(
    string? SecretKey,
    bool IsActive,
    string? RelayJoinCode,
    string? ServerHost,
    int ServerPort,
    string? ServerName,
    int MaxPlayers
);

public record WorldPlayerSyncRequest(
    float X,
    float Y,
    float FacingX,
    float FacingY,
    string? Location,
    bool InCutscene = false,
    string? HeldItemId = null,
    int ActionSeq = 0,
    string? ActionName = null,
    float ActionFacingX = 0f,
    float ActionFacingY = 0f,
    string? ActionItemId = null,
    bool Riding = false,
    string? HorseHat = null,
    string? Hat = null,
    string? Boots = null,
    int RodLevel = 0,
    string? Pose = null,
    float PoseX = 0f,
    float PoseY = 0f,
    bool Walking = false,
    bool Slowed = false,
    string? LeftRing = null,
    string? RightRing = null
);

public record WorldPlayerPresence(
    Guid UserId,
    // The login name stays on the server: other players only ever see the farmer's name.
    [property: System.Text.Json.Serialization.JsonIgnore] string Username,
    string Name,
    float X,
    float Y,
    float FacingX,
    float FacingY,
    string Location,
    FarmerDto? Farmer,
    DateTime LastSeenUtc
)
{
    /// <summary>Watching their own cutscene; not shown to other players.</summary>
    public bool InCutscene { get; init; }
    /// <summary>Item in the farmer's hands, so others see the tool or object they hold.</summary>
    public string? HeldItemId { get; init; }
    /// <summary>Increments for every action animation; a new value means "play it once".</summary>
    public int ActionSeq { get; init; }
    public string? ActionName { get; init; }
    public float ActionFacingX { get; init; }
    public float ActionFacingY { get; init; }
    /// <summary>The item an action used (the food being eaten), so others replay it with that item.</summary>
    public string? ActionItemId { get; init; }
    /// <summary>Riding their horse, and the hat it wears ("hat_N").</summary>
    public bool Riding { get; init; }
    public string? HorseHat { get; init; }
    /// <summary>Farmer.hat and boots, and FishingRod.upgradeLevel: how the farmer and their rod look.</summary>
    public string? Hat { get; init; }
    public string? Boots { get; init; }
    /// <summary>The rings worn that shine, so others see their light (Ring.onEquip's sharedLights).</summary>
    public string? LeftRing { get; init; }
    public string? RightRing { get; init; }
    public int RodLevel { get; init; }
    /// <summary>A frame held (a tool charging, the rod's state, a slingshot pulled), and where the bobber is or the aim.</summary>
    public string? Pose { get; init; }
    public float PoseX { get; init; }
    public float PoseY { get; init; }
    /// <summary>Farmer.running is off, and Stamina is 0 or less (a slower swing).</summary>
    public bool Walking { get; init; }
    public bool Slowed { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTime LastEmoteUtc { get; init; }
    /// <summary>A rewarded place on a season board (1 = best), 0 without one; and the title of a diamond season.</summary>
    public int Rank { get; init; }
    public string Title { get; init; } = "";
}

public record WorldSyncResponse(
    DateTime ServerTimeUtc,
    List<WorldPlayerPresence> Players
)
{
    /// <summary>A gift waiting for this farmer's answer.</summary>
    public FarmerGiftView? IncomingGift { get; init; }
    /// <summary>This farmer's own offer: still pending, or its final answer (sent once).</summary>
    public FarmerGiftView? OutgoingGift { get; init; }
    /// <summary>This farmer's own season-board place and title, for the tag above their head; 0 and "" without.</summary>
    public int YourRank { get; init; }
    public string YourTitle { get; init; } = "";
    /// <summary>Other farmers' horses standing on this (shared) map.</summary>
    public ParkedHorse[] Horses { get; init; } = [];
    /// <summary>Recent messages for everyone (Multiplayer.globalChatInfoMessage), newest last.</summary>
    public WorldAnnouncement[] Announcements { get; init; } = [];
}
