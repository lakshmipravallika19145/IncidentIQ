using IncidentIQ.Contracts;
using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Security;
using IncidentIQ.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Controllers;

[Route("api/projects/{projectId:guid}/logs")]
public class LogsController(AppDbContext db, ProjectAccess access) : ApiBase(access)
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<LogDto>>> Search(Guid projectId, [FromQuery] Guid? serviceId, [FromQuery] string? level,
        [FromQuery] string? q, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = db.Logs.AsNoTracking().Where(l => l.ProjectId == projectId);
        if (serviceId is not null) query = query.Where(l => l.ServiceId == serviceId);
        if (!string.IsNullOrWhiteSpace(level))
        {
            if (!Enum.TryParse<LogSeverity>(level, true, out var min)) return Problem400("Unknown log level.");
            var levels = Enum.GetValues<LogSeverity>().Where(v => v >= min).ToList();
            query = query.Where(l => levels.Contains(l.Level));
        }
        if (from is not null) query = query.Where(l => l.Timestamp >= from.Value.ToUniversalTime());
        if (to is not null) query = query.Where(l => l.Timestamp <= to.Value.ToUniversalTime());
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = "%" + q.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(l => EF.Functions.ILike(l.Message, pattern));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(l => l.Timestamp).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(l => new { l.Id, l.ServiceId, ServiceName = l.Service != null ? l.Service.Name : null, l.Timestamp, l.Level, l.Message, l.Source })
            .ToListAsync(ct);
        var items = rows.Select(l => new LogDto(l.Id, l.ServiceId, l.ServiceName, l.Timestamp, l.Level.ToString(), l.Message, l.Source)).ToList();
        return new PagedResult<LogDto>(items, total, page, pageSize);
    }

    /// <summary>Pattern grouping, error-by-hour counts and likely-cause hints over recent logs.</summary>
    [HttpGet("analysis")]
    public async Task<ActionResult<LogAnalysis>> Analysis(Guid projectId, [FromQuery] Guid? serviceId, [FromQuery] int hours = 24, CancellationToken ct = default)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        var since = DateTime.UtcNow.AddHours(-Math.Clamp(hours, 1, 24 * 30));
        var query = db.Logs.AsNoTracking().Where(l => l.ProjectId == projectId && l.Timestamp >= since);
        if (serviceId is not null) query = query.Where(l => l.ServiceId == serviceId);
        var rows = await query.OrderByDescending(l => l.Timestamp).Take(5000).Select(l => new { l.Timestamp, l.Level, l.Message }).ToListAsync(ct);
        return LogAnalyzer.Analyze(rows.Select(r => (r.Timestamp, r.Level, r.Message)).ToList());
    }
}
