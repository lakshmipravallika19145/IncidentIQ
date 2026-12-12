using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace IncidentIQ.Services;

/// <summary>Typed wrapper over IDistributedCache (Redis in production, in-memory fallback). Cache failures never break requests.</summary>
public class JsonCache(IDistributedCache cache, ILogger<JsonCache> log)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<T> GetOrCreateAsync<T>(string key, TimeSpan ttl, Func<Task<T>> factory, CancellationToken ct)
    {
        try
        {
            var cached = await cache.GetStringAsync(key, ct);
            if (cached is not null)
            {
                var value = JsonSerializer.Deserialize<T>(cached, Json);
                if (value is not null) return value;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Cache read failed for {Key}", key); }

        var created = await factory();
        try
        {
            await cache.SetStringAsync(key, JsonSerializer.Serialize(created, Json),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Cache write failed for {Key}", key); }
        return created;
    }

    public async Task RemoveAsync(string key, CancellationToken ct)
    {
        try { await cache.RemoveAsync(key, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Cache remove failed for {Key}", key); }
    }
}
