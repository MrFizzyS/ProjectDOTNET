using System.Security.Cryptography;
using System.Text;
using Auth.Api.Data;
using Auth.Api.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Auth.Api.Services;

public sealed class RefreshTokenService(
    ApplicationDbContext db, IJwtTokenService jwt, IOptions<JwtOptions> options)
{
    public static string Hash(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    private (string Raw, RefreshToken Entity) Create(string userId, string? ip)
    {
        var raw = jwt.GenerateRefreshToken();
        var entity = new RefreshToken
        {
            Id = Guid.NewGuid(), UserId = userId, TokenHash = Hash(raw),
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(options.Value.RefreshTokenDays),
            CreatedByIp = ip
        };
        db.RefreshTokens.Add(entity);
        return (raw, entity);
    }

    public async Task<(string Raw, RefreshToken Entity)> IssueAsync(string userId, string? ip, CancellationToken ct = default)
    {
        var pair = Create(userId, ip);
        await db.SaveChangesAsync(ct);
        return pair;
    }

    public async Task<(string Raw, RefreshToken Entity)?> RotateAsync(string raw, string? ip, CancellationToken ct = default)
    {
        var hash = Hash(raw);
        var old = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (old is null) return null;

        if (old.RevokedAt is not null)
        {
            await RevokeAllAsync(old.UserId, ct);
            return null;
        }
        if (old.ExpiresAt <= DateTime.UtcNow) return null;

        var pair = Create(old.UserId, ip);
        old.RevokedAt = DateTime.UtcNow;
        old.ReplacedByTokenHash = pair.Entity.TokenHash;
        await db.SaveChangesAsync(ct);
        return pair;
    }

    public async Task<bool> RevokeAsync(string raw, string requesterId, bool isAdmin, CancellationToken ct = default)
    {
        var hash = Hash(raw);
        var token = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null || (!isAdmin && token.UserId != requesterId)) return false;
        if (token.RevokedAt is null)
        {
            token.RevokedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        return true;
    }

    public Task RevokeAllAsync(string userId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        return db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }
}