using System.Security.Cryptography;
using System.Text;
using IncidentIQ.Data;
using IncidentIQ.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace IncidentIQ.Security;

public record ApiKeyIdentity(Guid ApiKeyId, Guid ProjectId);

/// <summary>Creates, hashes and validates project API keys used by applications to ingest logs.</summary>
public class ApiKeyService(AppDbContext db, IDistributedCache cache)
{
    private const string KeyPrefix = "iq";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    public static string Hash(string fullKey) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fullKey))).ToLowerInvariant();

    /// <summary>Format: iq_{prefix}_{secret}. Only the hash is persisted.</summary>
    public static (string FullKey, string Prefix, string Hash) Generate()
    {
        var prefix = Base64Url(RandomNumberGenerator.GetBytes(6));
        var secret = Base64Url(RandomNumberGenerator.GetBytes(32));
        var full = $"{KeyPrefix}_{prefix}_{secret}";
        return (full, prefix, Hash(full));
    }

    public static bool TryParse(string? key, out string prefix)
    {
        prefix = "";
        if (string.IsNullOrWhiteSpace(key) || key.Length > 128) return false;
        // Generated keys are alphanumeric apart from the two '_' separators.
        var parts = key.Split('_');
        if (parts.Length != 3 || parts[0] != KeyPrefix || parts[1].Length != 8 || parts[2].Length < 20) return false;
        prefix = parts[1];
        return true;
    }

    public async Task<ApiKeyIdentity?> ValidateAsync(string? key, CancellationToken ct)
    {
        if (!TryParse(key, out var prefix)) return null;
        var hash = Hash(key!);
        var cacheKey = "apikey:" + hash;

        var cached = await cache.GetStringAsync(cacheKey, ct);
        if (cached is not null)
        {
            var p = cached.Split('|');
            if (p.Length == 2 && Guid.TryParse(p[0], out var kid) && Guid.TryParse(p[1], out var pid))
                return new ApiKeyIdentity(kid, pid);
        }

        var entity = await db.ApiKeys.FirstOrDefaultAsync(k => k.Prefix == prefix && k.RevokedAt == null, ct);
        if (entity is null) return null;
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(entity.KeyHash), Encoding.ASCII.GetBytes(hash))) return null;

        entity.LastUsedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await cache.SetStringAsync(cacheKey, $"{entity.Id}|{entity.ProjectId}",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheTtl }, ct);
        return new ApiKeyIdentity(entity.Id, entity.ProjectId);
    }

    public async Task RevokeAsync(ApiKey key, CancellationToken ct)
    {
        key.RevokedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync("apikey:" + key.KeyHash, ct);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', 'A').Replace('/', 'B');
}
