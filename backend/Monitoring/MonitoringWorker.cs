using System.Collections.Concurrent;
using IncidentIQ.Data;
using IncidentIQ.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IncidentIQ.Monitoring;

/// <summary>
/// Background engine. Every poll interval it finds due services, claims them (in the database, so several API
/// instances never double-run a check), and executes them concurrently up to MaxConcurrentChecks.
/// A service is never probed twice at the same time.
/// </summary>
public sealed class MonitoringWorker(IServiceScopeFactory scopes, CheckCoordinator coordinator,
    IOptions<MonitoringOptions> options, ILogger<MonitoringWorker> log) : BackgroundService
{
    private readonly ConcurrentDictionary<Guid, Task> _inflight = new();

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var o = options.Value;
        using var gate = new SemaphoreSlim(Math.Max(1, o.MaxConcurrentChecks));
        await Task.Yield();
        log.LogInformation("Monitoring worker started (max concurrency {Max})", o.MaxConcurrentChecks);

        while (!stop.IsCancellationRequested)
        {
            try { await DispatchDueAsync(gate, stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Monitoring dispatch cycle failed"); }

            try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, o.PollIntervalSeconds)), stop); }
            catch (OperationCanceledException) { break; }
        }

        try { await Task.WhenAll(_inflight.Values); } catch { /* already logged per check */ }
    }

    private async Task DispatchDueAsync(SemaphoreSlim gate, CancellationToken stop)
    {
        foreach (var done in _inflight.Where(kv => kv.Value.IsCompleted).Select(kv => kv.Key).ToList())
            _inflight.TryRemove(done, out _);

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;

        var due = await db.Services.AsNoTracking()
            .Where(s => s.IsEnabled && s.NextCheckAt <= now)
            .OrderBy(s => s.NextCheckAt)
            .Select(s => new { s.Id, s.IntervalSeconds })
            .Take(500).ToListAsync(stop);

        foreach (var d in due)
        {
            if (!coordinator.TryBegin(d.Id)) continue; // already running (scheduled or manual)

            var claimed = await db.Services
                .Where(s => s.Id == d.Id && s.IsEnabled && s.NextCheckAt <= now)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.NextCheckAt, now.AddSeconds(d.IntervalSeconds)), stop);
            if (claimed == 0) { coordinator.End(d.Id); continue; }

            var id = d.Id;
            _inflight[id] = Task.Run(async () =>
            {
                try
                {
                    await gate.WaitAsync(stop);
                    try
                    {
                        using var checkScope = scopes.CreateScope();
                        await checkScope.ServiceProvider.GetRequiredService<CheckProcessor>().RunAsync(id, "scheduled", stop);
                    }
                    finally { gate.Release(); }
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                catch (Exception ex) { log.LogError(ex, "Health check for service {ServiceId} failed", id); }
                finally { coordinator.End(id); }
            }, CancellationToken.None);
        }
    }
}
