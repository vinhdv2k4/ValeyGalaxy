using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

public static class AuthTokens
{
    public static string? GetTokenHash(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return null;
        var token = header[7..].Trim();
        return token.Length == 64 ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))) : null;
    }

    /// <param name="readOnly">The user is only read (world presence, ten times a second per player): not tracked.</param>
    public static async Task<GameUser?> ResolveUser(HttpRequest request, GameDb db, bool readOnly = false)
    {
        var hash = GetTokenHash(request);
        if (hash == null) return null;
        var sessions = readOnly ? db.Sessions.AsNoTracking() : db.Sessions;
        var session = await sessions.Include(s => s.User).ThenInclude(u => u.Farmer)
            .SingleOrDefaultAsync(s => s.TokenHash == hash && s.ExpiresUtc > DateTime.UtcNow);
        return session?.User;
    }

    public static async Task<Guid?> ResolveUserId(HttpRequest request, GameDb db)
    {
        var hash = GetTokenHash(request);
        if (hash == null) return null;
        return await db.Sessions.AsNoTracking()
            .Where(s => s.TokenHash == hash && s.ExpiresUtc > DateTime.UtcNow)
            .Select(s => (Guid?)s.UserId)
            .SingleOrDefaultAsync();
    }
}
