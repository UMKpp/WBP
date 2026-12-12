using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using WBP.Domain.Entities;
using WBP.Infrastructure.Persistence;

namespace WBP.Infrastructure.Identity;

public sealed class RefreshSessions(ApplicationDbContext database)
{
    public (RefreshToken Record, string CookieValue) Create(Guid userId, DateTime nowUtc)
    {
        var cookieValue = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var record = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = Hash(cookieValue),
            CreatedAtUtc = nowUtc,
            ExpiresAtUtc = nowUtc.AddDays(7)
        };
        database.RefreshTokens.Add(record);
        return (record, cookieValue);
    }

    public Task<RefreshToken?> FindAsync(string? cookieValue, CancellationToken cancellationToken) =>
        cookieValue is { Length: 64 }
            ? database.RefreshTokens.SingleOrDefaultAsync(token => token.TokenHash == Hash(cookieValue), cancellationToken)
            : Task.FromResult<RefreshToken?>(null);

    public Task RevokeAllAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken) =>
        database.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.RevokedAtUtc, nowUtc), cancellationToken);

    private static string Hash(string cookieValue) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cookieValue)));
}
