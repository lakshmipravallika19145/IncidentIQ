using IncidentIQ.Data;
using IncidentIQ.Domain;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Services;

public record ServiceUptime(Guid ServiceId, string Name, string Status, int Checks, double UptimePercent, double AvgResponseMs);
public record ProjectSummary(int Services, int Healthy, int Degraded, int Down, int Paused, int Unknown, int OpenIncidents,
    double Uptime24h, double ErrorRate24h, double AvgResponseMs24h, double? MttrMinutes30d, int ChecksLast24h,
    List<SeriesPoint> Series, List<ServiceUptime> PerService, DateTime GeneratedAt);

public class DashboardService(AppDbContext db, JsonCache cache)
{
    public static string CacheKey(Guid projectId) => $"dashboard:{projectId}";

    public Task<ProjectSummary> GetAsync(Guid projectId, CancellationToken ct) =>
        cache.GetOrCreateAsync(CacheKey(projectId), TimeSpan.FromSeconds(10), () => BuildAsync(projectId, ct), ct);

    private async Task<ProjectSummary> BuildAsync(Guid projectId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var since = now.AddHours(-24);

        var services = await db.Services.AsNoTracking().Where(s => s.ProjectId == projectId)
            .Select(s => new { s.Id, s.Name, s.Status }).ToListAsync(ct);

        var checks = await db.HealthChecks.AsNoTracking()
            .Where(c => c.ProjectId == projectId && c.CheckedAt >= since)
            .OrderByDescending(c => c.CheckedAt).Take(50000)
            .Select(c => new { c.ServiceId, c.CheckedAt, c.Success, c.ResponseTimeMs }).ToListAsync(ct);

        var openIncidents = await db.Incidents.CountAsync(i => i.ProjectId == projectId && i.ResolvedAt == null, ct);

        var resolved = await db.Incidents.AsNoTracking()
            .Where(i => i.ProjectId == projectId && i.ResolvedAt != null && i.ResolvedAt >= now.AddDays(-30))
            .Select(i => new { i.StartedAt, i.ResolvedAt }).ToListAsync(ct);
        double? mttr = resolved.Count == 0 ? null : Math.Round(resolved.Average(i => (i.ResolvedAt!.Value - i.StartedAt).TotalMinutes), 1);

        var overall = MetricsCalculator.Compute(checks.Select(c => (c.Success, false, c.ResponseTimeMs)).ToList());
        var series = MetricsCalculator.Bucket(checks.Select(c => (c.CheckedAt, c.Success, c.ResponseTimeMs)), TimeSpan.FromHours(1));

        var perService = services.Select(s =>
        {
            var mine = checks.Where(c => c.ServiceId == s.Id).Select(c => (c.Success, false, c.ResponseTimeMs)).ToList();
            var m = MetricsCalculator.Compute(mine);
            return new ServiceUptime(s.Id, s.Name, s.Status.ToString(), m.TotalChecks, m.UptimePercent, m.AvgResponseMs);
        }).OrderBy(s => s.Name).ToList();

        int Count(ServiceStatus st) => services.Count(s => s.Status == st);
        return new ProjectSummary(services.Count, Count(ServiceStatus.Healthy), Count(ServiceStatus.Degraded), Count(ServiceStatus.Down),
            Count(ServiceStatus.Paused), Count(ServiceStatus.Unknown), openIncidents,
            overall.UptimePercent, overall.ErrorRatePercent, overall.AvgResponseMs, mttr, checks.Count, series, perService, now);
    }
}
