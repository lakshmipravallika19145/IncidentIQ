using IncidentIQ.Contracts;
using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Security;
using IncidentIQ.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Controllers;

[Route("api/projects/{projectId:guid}")]
public class AnalyticsController(AppDbContext db, ProjectAccess access, DashboardService dashboard) : ApiBase(access)
{
    public record ServiceMetricsDto(ServiceMetrics Metrics, List<SeriesPoint> Series, int Hours);

    [HttpGet("dashboard")]
    public async Task<ActionResult<ProjectSummary>> Dashboard(Guid projectId, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        return await dashboard.GetAsync(projectId, ct);
    }

    [HttpGet("services/{serviceId:guid}/metrics")]
    public async Task<ActionResult<ServiceMetricsDto>> ServiceMetricsFor(Guid projectId, Guid serviceId, [FromQuery] int hours = 24, CancellationToken ct = default)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        hours = Math.Clamp(hours, 1, 24 * 30);
        if (!await db.Services.AnyAsync(s => s.Id == serviceId && s.ProjectId == projectId, ct)) return NotFound();

        var since = DateTime.UtcNow.AddHours(-hours);
        var rows = await db.HealthChecks.AsNoTracking()
            .Where(c => c.ServiceId == serviceId && c.CheckedAt >= since)
            .OrderByDescending(c => c.CheckedAt).Take(50000)
            .Select(c => new { c.CheckedAt, c.Success, c.Degraded, c.ResponseTimeMs }).ToListAsync(ct);

        var bucket = hours <= 6 ? TimeSpan.FromMinutes(5) : hours <= 48 ? TimeSpan.FromHours(1) : TimeSpan.FromHours(6);
        return new ServiceMetricsDto(
            MetricsCalculator.Compute(rows.Select(r => (r.Success, r.Degraded, r.ResponseTimeMs)).ToList()),
            MetricsCalculator.Bucket(rows.Select(r => (r.CheckedAt, r.Success, r.ResponseTimeMs)), bucket), hours);
    }

    /// <summary>Service dependency graph for visualisation. Edge direction: dependent service -> its upstream dependency.</summary>
    [HttpGet("graph")]
    public async Task<ActionResult<GraphDto>> Graph(Guid projectId, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        var openServiceIds = await db.Incidents.AsNoTracking().Where(i => i.ProjectId == projectId && i.ResolvedAt == null).Select(i => i.ServiceId).ToListAsync(ct);
        var nodes = await db.Services.AsNoTracking().Where(s => s.ProjectId == projectId)
            .Select(s => new { s.Id, s.Name, s.Status, s.Url }).ToListAsync(ct);
        var edges = await db.Dependencies.AsNoTracking().Where(d => d.Service!.ProjectId == projectId)
            .Select(d => new GraphEdge(d.ServiceId, d.DependsOnServiceId)).ToListAsync(ct);
        return new GraphDto(nodes.Select(n => new GraphNode(n.Id, n.Name, n.Status.ToString(), n.Url, openServiceIds.Contains(n.Id))).ToList(), edges);
    }
}
