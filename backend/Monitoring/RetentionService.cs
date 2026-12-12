using IncidentIQ.Data;
using IncidentIQ.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IncidentIQ.Monitoring;

/// <summary>Deletes monitoring history and logs older than each project's configured retention window.</summary>
public class RetentionService(AppDbContext db, IOptions<MonitoringOptions> options)
{
    public async Task<(int Checks, int Logs, int Notifications)> PurgeAsync(DateTime now, CancellationToken ct)
    {
        int checks = 0, logs = 0;
        var projects = await db.Projects.AsNoTracking().Select(p => new { p.Id, p.RetentionDays }).ToListAsync(ct);
        foreach (var p in projects)
        {
            var days = p.RetentionDays > 0 ? p.RetentionDays : options.Value.DefaultRetentionDays;
            var cutoff = now.AddDays(-days);
            var projectId = p.Id;
            checks += await db.HealthChecks.Where(c => c.ProjectId == projectId && c.CheckedAt < cutoff).ExecuteDeleteAsync(ct);
            logs += await db.Logs.Where(l => l.ProjectId == projectId && l.Timestamp < cutoff).ExecuteDeleteAsync(ct);
        }
        var notificationCutoff = now.AddDays(-90);
        var notes = await db.Notifications.Where(n => n.ReadAt != null && n.CreatedAt < notificationCutoff).ExecuteDeleteAsync(ct);
        return (checks, logs, notes);
    }
}

public sealed class RetentionWorker(IServiceScopeFactory scopes, IOptions<MonitoringOptions> options, ILogger<RetentionWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(1), stop); } catch (OperationCanceledException) { return; }
        var interval = TimeSpan.FromMinutes(Math.Max(5, options.Value.RetentionSweepMinutes));
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var (checks, logs, notes) = await scope.ServiceProvider.GetRequiredService<RetentionService>().PurgeAsync(DateTime.UtcNow, stop);
                if (checks + logs + notes > 0)
                    log.LogInformation("Retention purge removed {Checks} checks, {Logs} logs, {Notifications} notifications", checks, logs, notes);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogError(ex, "Retention purge failed"); }

            try { await Task.Delay(interval, stop); } catch (OperationCanceledException) { return; }
        }
    }
}
