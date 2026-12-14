using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// SRP: Manages session lifecycle - token issuance, validation, and revocation.
/// Single responsibility: only handles session persistence and token hashing.
/// </summary>
public sealed class SessionService : ISessionService
{
    private const int TokenLengthBytes = 32;
    private const int SessionDays = 7;
    /// <summary>Signed-in devices kept per account; signing in again drops the oldest.</summary>
    private const int MaxSessionsPerUser = 10;

    private readonly GameDb _db;

    public SessionService(GameDb db)
    {
        _db = db;
    }

    public async Task<AuthResponse> IssueSessionAsync(GameUser user)
    {
        var now = DateTime.UtcNow;
        // Expired sessions are never used again: remove them, and keep each account to its newest devices.
        await _db.Sessions.Where(s => s.ExpiresUtc <= now).ExecuteDeleteAsync();
        var surplus = await _db.Sessions.Where(s => s.UserId == user.Id)
            .OrderByDescending(s => s.ExpiresUtc).Skip(MaxSessionsPerUser - 1).Select(s => s.Id).ToListAsync();
        if (surplus.Count > 0) await _db.Sessions.Where(s => surplus.Contains(s.Id)).ExecuteDeleteAsync();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(TokenLengthBytes));
        var session = new GameSession
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = HashToken(token),
            ExpiresUtc = DateTime.UtcNow.AddDays(SessionDays)
        };

        _db.Sessions.Add(session);
        await _db.SaveChangesAsync();

        return new AuthResponse(token, user.Username, user.Email, user.Farmer?.ToDto());
    }

    public async Task<GameUser?> ResolveUserAsync(string tokenHash)
    {
        var session = await _db.Sessions
            .Include(s => s.User)
            .ThenInclude(u => u.Farmer)
            .SingleOrDefaultAsync(s => s.TokenHash == tokenHash && s.ExpiresUtc > DateTime.UtcNow);

        return session?.User;
    }

    public async Task<bool> RevokeSessionAsync(string tokenHash)
    {
        var session = await _db.Sessions.SingleOrDefaultAsync(s => s.TokenHash == tokenHash);
        if (session == null) return false;

        _db.Sessions.Remove(session);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task RevokeAllSessionsAsync(Guid userId) =>
        await _db.Sessions.Where(s => s.UserId == userId).ExecuteDeleteAsync();

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
