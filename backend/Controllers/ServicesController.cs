using IncidentIQ.Contracts;
using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Monitoring;
using IncidentIQ.Security;
using IncidentIQ.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Controllers;

[Route("api/projects/{projectId:guid}/services")]
public class ServicesController(AppDbContext db, ProjectAccess access, TargetGuard guard, CheckCoordinator coordinator,
    CheckProcessor processor, JsonCache cache) : ApiBase(access)
{
    private const int MaxServicesPerProject = 200;

    private async Task<List<ServiceDto>> LoadAsync(Guid projectId, Guid? only, CancellationToken ct)
    {
        var services = await db.Services.AsNoTracking().Where(s => s.ProjectId == projectId && (only == null || s.Id == only)).OrderBy(s => s.Name).ToListAsync(ct);
        var ids = services.Select(s => s.Id).ToList();
        var deps = await db.Dependencies.AsNoTracking().Where(d => ids.Contains(d.ServiceId)).ToListAsync(ct);
        return services.Select(s => s.ToDto(deps.Where(d => d.ServiceId == s.Id).Select(d => d.DependsOnServiceId).ToList())).ToList();
    }

    [HttpGet]
    public async Task<ActionResult<List<ServiceDto>>> List(Guid projectId, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        return await LoadAsync(projectId, null, ct);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ServiceDto>> Get(Guid projectId, Guid id, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        var list = await LoadAsync(projectId, id, ct);
        return list.Count == 0 ? NotFound() : list[0];
    }

    [HttpPost]
    public async Task<ActionResult<ServiceDto>> Create(Guid projectId, ServiceRequest request, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Developer, ct) is { } denied) return denied;
        if (await db.Services.CountAsync(s => s.ProjectId == projectId, ct) >= MaxServicesPerProject) return Problem400($"A project can have at most {MaxServicesPerProject} services.");

        var (ok, reason) = await guard.ValidateAsync(request.Url.Trim(), ct);
        if (!ok) return Problem400(reason!);
        var name = request.Name.Trim();
        if (await db.Services.AnyAsync(s => s.ProjectId == projectId && s.Name == name, ct)) return Conflict(new ProblemDetails { Title = "A service with that name already exists." });

        var s = new MonitoredService { ProjectId = projectId };
        Apply(s, request);
        s.Name = name;
        s.Status = request.IsEnabled ? ServiceStatus.Unknown : ServiceStatus.Paused;
        s.NextCheckAt = DateTime.UtcNow;
        db.Services.Add(s);

        if (request.DependsOn is { Count: > 0 })
        {
            var error = await ValidateDependenciesAsync(projectId, s.Id, request.DependsOn, ct);
            if (error is not null) return Problem400(error);
            foreach (var dep in request.DependsOn.Distinct()) db.Dependencies.Add(new ServiceDependency { ServiceId = s.Id, DependsOnServiceId = dep });
        }
        db.Audit(projectId, UserId, "service.create", s.Name);
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync(DashboardService.CacheKey(projectId), ct);
        return CreatedAtAction(nameof(Get), new { projectId, id = s.Id }, (await LoadAsync(projectId, s.Id, ct))[0]);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ServiceDto>> Update(Guid projectId, Guid id, ServiceRequest request, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Developer, ct) is { } denied) return denied;
        var s = await db.Services.FirstOrDefaultAsync(x => x.Id == id && x.ProjectId == projectId, ct);
        if (s is null) return NotFound();

        var (ok, reason) = await guard.ValidateAsync(request.Url.Trim(), ct);
        if (!ok) return Problem400(reason!);
        var name = request.Name.Trim();
        if (await db.Services.AnyAsync(x => x.ProjectId == projectId && x.Name == name && x.Id != id, ct)) return Conflict(new ProblemDetails { Title = "A service with that name already exists." });

        if (request.DependsOn is not null)
        {
            var error = await ValidateDependenciesAsync(projectId, id, request.DependsOn, ct);
            if (error is not null) return Problem400(error);
            await ReplaceDependenciesAsync(id, request.DependsOn, ct);
        }

        var wasEnabled = s.IsEnabled;
        Apply(s, request);
        s.Name = name;
        ApplyEnabledChange(s, wasEnabled);
        db.Audit(projectId, UserId, "service.update", s.Name);
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync(DashboardService.CacheKey(projectId), ct);
        return (await LoadAsync(projectId, id, ct))[0];
    }

    public record MonitoringToggle(bool Enabled);

    /// <summary>Enable or disable monitoring without touching any other setting.</summary>
    [HttpPatch("{id:guid}/monitoring")]
    public async Task<ActionResult<ServiceDto>> Toggle(Guid projectId, Guid id, MonitoringToggle body, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Developer, ct) is { } denied) return denied;
        var s = await db.Services.FirstOrDefaultAsync(x => x.Id == id && x.ProjectId == projectId, ct);
        if (s is null) return NotFound();
        var was = s.IsEnabled;
        s.IsEnabled = body.Enabled;
        ApplyEnabledChange(s, was);
        db.Audit(projectId, UserId, body.Enabled ? "service.enable" : "service.disable", s.Name);
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync(DashboardService.CacheKey(projectId), ct);
        return (await LoadAsync(projectId, id, ct))[0];
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid projectId, Guid id, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Developer, ct) is { } denied) return denied;
        var s = await db.Services.FirstOrDefaultAsync(x => x.Id == id && x.ProjectId == projectId, ct);
        if (s is null) return NotFound();
        db.Audit(projectId, UserId, "service.delete", s.Name);
        db.Services.Remove(s);
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync(DashboardService.CacheKey(projectId), ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/dependencies")]
    public async Task<ActionResult<ServiceDto>> SetDependencies(Guid projectId, Guid id, DependenciesRequest request, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Developer, ct) is { } denied) return denied;
        if (!await db.Services.AnyAsync(x => x.Id == id && x.ProjectId == projectId, ct)) return NotFound();
        var error = await ValidateDependenciesAsync(projectId, id, request.DependsOn, ct);
        if (error is not null) return Problem400(error);
        await ReplaceDependenciesAsync(id, request.DependsOn, ct);
        db.Audit(projectId, UserId, "service.dependencies", id.ToString());
        await db.SaveChangesAsync(ct);
        return (await LoadAsync(projectId, id, ct))[0];
    }

    [HttpPost("{id:guid}/check")]
    public async Task<ActionResult<CheckDto>> CheckNow(Guid projectId, Guid id, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Developer, ct) is { } denied) return denied;
        if (!await db.Services.AnyAsync(x => x.Id == id && x.ProjectId == projectId, ct)) return NotFound();
        if (!coordinator.TryBegin(id)) return Conflict(new ProblemDetails { Title = "A check for this service is already running." });
        try
        {
            var result = await processor.RunAsync(id, "manual", ct);
            return result is null ? NotFound() : result.ToDto();
        }
        finally { coordinator.End(id); }
    }

    [HttpGet("{id:guid}/checks")]
    public async Task<ActionResult<List<CheckDto>>> Checks(Guid projectId, Guid id, [FromQuery] int hours = 24, [FromQuery] int limit = 500, CancellationToken ct = default)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        hours = Math.Clamp(hours, 1, 24 * 90);
        limit = Math.Clamp(limit, 1, 2000);
        var since = DateTime.UtcNow.AddHours(-hours);
        var rows = await db.HealthChecks.AsNoTracking()
            .Where(c => c.ProjectId == projectId && c.ServiceId == id && c.CheckedAt >= since)
            .OrderByDescending(c => c.CheckedAt).Take(limit).ToListAsync(ct);
        rows.Reverse();
        return rows.Select(r => r.ToDto()).ToList();
    }

    private static void Apply(MonitoredService s, ServiceRequest r)
    {
        s.Description = r.Description?.Trim();
        s.Url = r.Url.Trim();
        s.Method = r.Method.ToUpperInvariant();
        s.IntervalSeconds = r.IntervalSeconds;
        s.TimeoutSeconds = r.TimeoutSeconds;
        s.ExpectedStatusCode = r.ExpectedStatusCode;
        s.LatencyThresholdMs = r.LatencyThresholdMs;
        s.FailureThreshold = r.FailureThreshold;
        s.RecoveryThreshold = r.RecoveryThreshold;
        s.IsEnabled = r.IsEnabled;
        s.UpdatedAt = DateTime.UtcNow;
    }

    private static void ApplyEnabledChange(MonitoredService s, bool wasEnabled)
    {
        if (wasEnabled == s.IsEnabled) return;
        s.ConsecutiveFailures = s.ConsecutiveSlow = s.ConsecutiveHealthy = 0;
        s.Status = s.IsEnabled ? ServiceStatus.Unknown : ServiceStatus.Paused;
        if (s.IsEnabled) s.NextCheckAt = DateTime.UtcNow;
    }

    private async Task<string?> ValidateDependenciesAsync(Guid projectId, Guid serviceId, List<Guid> dependsOn, CancellationToken ct)
    {
        var distinct = dependsOn.Distinct().ToList();
        if (distinct.Contains(serviceId)) return "A service cannot depend on itself.";
        var valid = await db.Services.CountAsync(s => s.ProjectId == projectId && distinct.Contains(s.Id), ct);
        if (valid != distinct.Count) return "All dependencies must be services in the same project.";

        var edges = await db.Dependencies.AsNoTracking().Where(d => d.Service!.ProjectId == projectId)
            .Select(d => new { d.ServiceId, d.DependsOnServiceId }).ToListAsync(ct);
        return DependencyGraph.WouldCreateCycle(edges.Select(e => (e.ServiceId, e.DependsOnServiceId)), serviceId, distinct)
            ? "These dependencies would create a cycle." : null;
    }

    private async Task ReplaceDependenciesAsync(Guid serviceId, IEnumerable<Guid> dependsOn, CancellationToken ct)
    {
        var existing = await db.Dependencies.Where(d => d.ServiceId == serviceId).ToListAsync(ct);
        db.Dependencies.RemoveRange(existing);
        foreach (var dep in dependsOn.Distinct()) db.Dependencies.Add(new ServiceDependency { ServiceId = serviceId, DependsOnServiceId = dep });
    }
}
