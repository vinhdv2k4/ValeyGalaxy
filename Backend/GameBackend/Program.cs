using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

// ──────────────────────────────────────────────────────────────
// Composition Root (DIP): wires abstractions to implementations.
// No business logic lives here - only service registration and
// middleware pipeline configuration.
// ──────────────────────────────────────────────────────────────

var builder = WebApplication.CreateBuilder(args);
// Machine-only development settings (the local admin password) live in an untracked file,
// never in Git, and are never read by a published or production server.
if (builder.Environment.IsDevelopment())
    builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);

// ── Database ───────────────────────────────────────────────────
var postgres = DeploymentConfiguration.PostgresConnectionString(builder.Configuration, builder.Environment.IsProduction());
var listenUrl = DeploymentConfiguration.ListenUrl(builder.Configuration);
if (listenUrl != null) builder.WebHost.UseUrls(listenUrl);
builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.Limits.MaxRequestBodySize = HttpHardening.MaxRequestBodyBytes;
    kestrel.AddServerHeader = false;
});
var sqlitePath = builder.Configuration["GAME_DB_PATH"] ??
    Path.Combine(builder.Environment.ContentRootPath, "data", "game.db");
if (string.IsNullOrWhiteSpace(postgres))
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(sqlitePath))!);

var sqliteTuning = new SqliteConnectionTuning();
builder.Services.AddDbContext<GameDb>(options =>
{
    if (string.IsNullOrWhiteSpace(postgres))
        options.UseSqlite($"Data Source={sqlitePath}").AddInterceptors(sqliteTuning);
    else options.UseNpgsql(postgres);
});

// ── DI: Register services (DIP) ───────────────────────────────
builder.Services.AddSingleton<ISecureIdHasher, SecureIdHasher>();
builder.Services.AddScoped<ISessionService, SessionService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddSingleton<IItemCatalog, JsonItemCatalog>();
builder.Services.AddSingleton<IRandomSource, SecureRandomSource>();
builder.Services.AddSingleton<IFishingTreasureRules, StardewFishingTreasureRules>();
builder.Services.AddSingleton<FishingTreasureService>();
builder.Services.AddSingleton<ILandTypeCatalog, LandTypeCatalog>();
builder.Services.AddScoped<ILandPlotService, LandPlotService>();

// ── Proxies ────────────────────────────────────────────────────
// Behind Railway or a Cloudflare tunnel every request arrives from the proxy; rate limits need
// the player's address from X-Forwarded-For. Loopback proxies (cloudflared) are trusted by
// default; set ForwardedHeaders__TrustAllProxies=true only where the API is reachable through
// the platform proxy alone (Railway), otherwise a client could forge its address.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    if (builder.Configuration.GetValue<bool>("ForwardedHeaders:TrustAllProxies"))
    {
        // ForwardLimit = 1 reads only the address the platform proxy appended last, so entries a
        // client forges further left are ignored, as long as the API is not reachable directly.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    }
});

// ── Rate limiting ──────────────────────────────────────────────
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Name the route that hit the limit, so a client request loop can be found from the log.
    options.OnRejected = (context, _) =>
    {
        context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("RateLimit")
            .LogWarning("429 for {Method} {Path}", context.HttpContext.Request.Method,
                context.HttpContext.Request.Path.Value);
        return ValueTask.CompletedTask;
    };
    // Every game, world and admin call: a token bucket per signed-in account (per address
    // before sign-in). 60 calls a second (bursts of 240) covers presence (10/s), logging in and
    // fast play with room to spare; a real flood is still cut.
    var perAccount = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        // Every /api route: game, world, TV economy, accounts and health checks alike. Register and
        // login also keep their stricter per-address "auth" policy on top of this bucket.
        string path = context.Request.Path.Value ?? "";
        if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            return RateLimitPartition.GetNoLimiter("open");
        string auth = context.Request.Headers.Authorization.ToString();
        string key = auth.Length > 0
            ? "user:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(auth)))
            : "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "local");
        return RateLimitPartition.GetTokenBucketLimiter(key, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = 240,
            TokensPerPeriod = 60,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
    // The account bucket is keyed by the Authorization header, which a client chooses: sending a
    // new made-up token on every call would get a fresh bucket each time. A wider bucket per
    // address (the player's own, from X-Forwarded-For behind the tunnel) caps that, while still
    // leaving room for several farmers playing from one home or school network.
    var perAddress = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        string path = context.Request.Path.Value ?? "";
        var address = context.Connection.RemoteIpAddress;
        // Only the in-process test host has no address; Kestrel always sets one.
        if (address == null || !path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            return RateLimitPartition.GetNoLimiter("open");
        return RateLimitPartition.GetTokenBucketLimiter("addr:" + address, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = 960,
            TokensPerPeriod = 240,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
    options.GlobalLimiter = PartitionedRateLimiter.CreateChained(perAccount, perAddress);
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});

// The season boards and the land auctions run on the real clock; tests move them themselves.
if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<SeasonRankingClock>();
    builder.Services.AddHostedService<AuctionClock>();
}

// A body that is not valid JSON (or misses a required parameter) throws, so the answer below
// is an ApiError in Vietnamese with a code instead of ASP.NET's own English 400.
builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

var app = builder.Build();
AdminAccess.Configure(app.Configuration);
_ = app.Services.GetRequiredService<IItemCatalog>();
_ = app.Services.GetRequiredService<ILandTypeCatalog>();

// ── Database initialization ────────────────────────────────────
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<GameDb>();
    var catalog = scope.ServiceProvider.GetRequiredService<IItemCatalog>();
    await db.Database.EnsureCreatedAsync();
    // SQLite: write-ahead logging lets players read while another one saves (kept in the file).
    if (db.Database.IsSqlite()) await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
    await FarmerEndpoints.EnsureFarmerColumns(db);
    await GameStateEndpoints.EnsureStateTable(db);
    await PresenceEndpoints.EnsurePresenceTable(db);
    await LandEndpoints.EnsureLandTables(db);
    await MoneyLedger.EnsureTable(db);
    await PlayerNotices.EnsureTable(db);
    await TvEconomyEndpoints.EnsureTables(db);
    await LeaderRewards.EnsureTables(db);
    await SeasonRanking.EnsureTable(db);
    await GameStateEndpoints.EnsureAdminTables(db);
    await AdminAccess.SeedAsync(db, app.Configuration, app.Logger,
        requireStrongPassword: !app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"));
    await DatabaseSeeder.EnsureTablesAndSeedAsync(db, catalog);
}

app.UseForwardedHeaders();
// Never show stack traces to players: outside Development (and the test host) an unexpected
// error is logged on the server and answered with a plain message.
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
    app.UseExceptionHandler(error => error.Run(context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        return context.Response.WriteAsJsonAsync(new ApiError("Máy chủ gặp lỗi, hãy thử lại."));
    }));
app.Use(HttpHardening.Apply);
app.Use(async (context, next) =>
{
    try { await next(context); }
    catch (BadHttpRequestException error) when (!context.Response.HasStarted)
    {
        context.Response.Clear();
        context.Response.StatusCode = error.StatusCode;
        await context.Response.WriteAsJsonAsync(new ApiError(
            error.StatusCode == StatusCodes.Status413PayloadTooLarge ? "Yêu cầu quá lớn." : GameErrors.InvalidRequest)
            { Code = GameErrors.Codes.InvalidRequest });
    }
});
app.UseRateLimiter();

// ── Endpoints (SRP: each module maps its own routes) ───────────
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/api/health/ready", async (GameDb db) =>
    await ReadinessCache.CanConnectAsync(db)
        ? Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
app.MapAuth();
app.MapPresence();
app.MapFarmer();
app.MapGameState();
app.MapItemEndpoints();
app.MapLandEndpoints();
app.MapTvEconomy();
app.MapLeaderRewards();
app.MapPlayerNotices();
app.MapWorldSession();
app.MapAdmin();

app.Run();

// ── Shared DTOs and records ────────────────────────────────────
public partial class Program { }

/// <summary>
/// The anonymous readiness probe touches the database at most every few seconds, so flooding
/// it cannot drain the connection pool.
/// </summary>
internal static class ReadinessCache
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTime checkedUtc = DateTime.MinValue;
    private static bool ready;

    public static async Task<bool> CanConnectAsync(GameDb db)
    {
        if (DateTime.UtcNow - checkedUtc < TimeSpan.FromSeconds(5)) return ready;
        await Gate.WaitAsync();
        try
        {
            if (DateTime.UtcNow - checkedUtc >= TimeSpan.FromSeconds(5))
            {
                ready = await db.Database.CanConnectAsync();
                checkedUtc = DateTime.UtcNow;
            }
            return ready;
        }
        finally { Gate.Release(); }
    }
}
/// <summary>
/// Request size cap and response headers for an API that is reachable from the Internet.
/// Every game request is a small JSON object; Kestrel's default 30 MB body would let one call
/// make the server parse megabytes of JSON.
/// </summary>
public static class HttpHardening
{
    public const long MaxRequestBodyBytes = 64 * 1024;

    public static Task Apply(HttpContext context, RequestDelegate next)
    {
        // Kestrel's own limit (set below) also covers chunked bodies; this check answers a
        // declared oversize body before any of it is read, on every host.
        if (context.Request.ContentLength > MaxRequestBodyBytes)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return Task.CompletedTask;
        }
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        // Replies carry one player's save: no shared cache (or browser) may keep them.
        headers.CacheControl = "no-store";
        return next(context);
    }
}

/// <summary>An error for the player: Vietnamese text plus, for errors the client acts on, a stable code (see GameErrors).</summary>
public record ApiError(string Error)
{
    public string? Code { get; init; } = GameErrors.CodeOf(Error);
}
public record RegisterRequest(string? Username, string? Email, string? Password, string? ConfirmPassword);
public record LoginRequest(string? Identity, string? Password);
public record AccountResponse(string Username, string Email, FarmerDto? Farmer);
public record AuthResponse(string Token, string Username, string Email, FarmerDto? Farmer);
public record FarmerDto(string Name, string FarmName, string FavoriteThing, int Gender, int Hair, int Skin,
    int Shirt, int Pants, int FarmType, int Pet, int HairColor, int EyeColor,
    int Accessory = -1, int PetBreed = 0, int HairColorRgb = 0, int EyeColorRgb = 0, int PantsColorRgb = 0,
    int IntroMode = 0);
