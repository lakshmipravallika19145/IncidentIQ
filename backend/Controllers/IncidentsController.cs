using System.Text;
using IncidentIQ.Contracts;
using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Security;
using IncidentIQ.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Controllers;

[Route("api/projects/{projectId:guid}/incidents")]
public class IncidentsController(AppDbContext db, ProjectAccess access, IncidentService incidents, InvestigationService investigation) : ApiBase(access)
{
    private sealed record IncidentRow(Guid Id, Guid ProjectId, Guid ServiceId, string ServiceName, string Title, IncidentSeverity Severity,
        IncidentStatus Status, string? AssigneeId, string? AssigneeName, string? RootCause, DateTime StartedAt, DateTime? AcknowledgedAt,
        DateTime? ResolvedAt, Guid? ParentIncidentId, string? DetectionReason, int ChildCount)
    {
        public IncidentDto ToDto() => new(Id, ProjectId, ServiceId, ServiceName, Title, Severity.ToString(), Status.ToString(), AssigneeId,
            AssigneeName, RootCause, StartedAt, AcknowledgedAt, ResolvedAt, ParentIncidentId, DetectionReason, ChildCount);
    }

    private sealed record RelatedRow(Guid Id, string Title, string ServiceName, IncidentSeverity Severity, IncidentStatus Status)
    {
        public RelatedIncidentDto ToDto() => new(Id, Title, ServiceName, Severity.ToString(), Status.ToString());
    }

    private IQueryable<IncidentRow> Rows(Guid projectId) =>
        db.Incidents.AsNoTracking().Where(i => i.ProjectId == projectId).Select(i => new IncidentRow(
            i.Id, i.ProjectId, i.ServiceId, i.Service!.Name, i.Title, i.Severity, i.Status,
            i.AssigneeId,
            db.Users.Where(u => u.Id == i.AssigneeId).Select(u => u.DisplayName != "" ? u.DisplayName : u.Email).FirstOrDefault(),
            i.RootCause, i.StartedAt, i.AcknowledgedAt, i.ResolvedAt, i.ParentIncidentId, i.DetectionReason,
            db.Incidents.Count(c => c.ParentIncidentId == i.Id)));

    private async Task<IncidentDto> LoadDtoAsync(Guid projectId, Guid id, CancellationToken ct) =>
        (await Rows(projectId).FirstAsync(i => i.Id == id, ct)).ToDto();

    /// <param name="active">true = unresolved only, false = resolved/closed only, omitted = all.</param>
    [HttpGet]
    public async Task<ActionResult<List<IncidentDto>>> List(Guid projectId, [FromQuery] bool? active, [FromQuery] Guid? serviceId, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        var q = Rows(projectId);
        if (active == true) q = q.Where(i => i.ResolvedAt == null);
        if (active == false) q = q.Where(i => i.ResolvedAt != null);
        if (serviceId is not null) q = q.Where(i => i.ServiceId == serviceId);
        var rows = await q.OrderByDescending(i => i.StartedAt).Take(300).ToListAsync(ct);
        return rows.Select(r => r.ToDto()).ToList();
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<IncidentDetailDto>> Get(Guid projectId, Guid id, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        var row = await Rows(projectId).FirstOrDefaultAsync(i => i.Id == id, ct);
        if (row is null) return NotFound();
        var dto = row.ToDto();

        var events = await (from e in db.IncidentEvents.AsNoTracking().Where(e => e.IncidentId == id)
                            join u in db.Users on e.ActorId equals u.Id into gj
                            from u in gj.DefaultIfEmpty()
                            orderby e.At
                            select new IncidentEventDto(e.Id, e.At, e.Type, e.Message, u != null ? (u.DisplayName != "" ? u.DisplayName : u.Email) : null))
            .ToListAsync(ct);

        RelatedIncidentDto? parent = null;
        if (dto.ParentIncidentId is { } pid)
            parent = (await db.Incidents.AsNoTracking().Where(i => i.Id == pid)
                .Select(i => new RelatedRow(i.Id, i.Title, i.Service!.Name, i.Severity, i.Status)).FirstOrDefaultAsync(ct))?.ToDto();

        var childRows = await db.Incidents.AsNoTracking().Where(i => i.ParentIncidentId == id)
            .Select(i => new RelatedRow(i.Id, i.Title, i.Service!.Name, i.Severity, i.Status)).ToListAsync(ct);
        var children = childRows.Select(c => c.ToDto()).ToList();

        var reports = await db.IncidentReports.AsNoTracking().Where(r => r.IncidentId == id).OrderByDescending(r => r.CreatedAt).Take(10)
            .Select(r => new IncidentReportDto(r.Id, r.Kind, r.Model, r.Content, r.CreatedAt)).ToListAsync(ct);

        return new IncidentDetailDto(dto, events, parent, children, reports);
    }

    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<IncidentDto>> Update(Guid projectId, Guid id, UpdateIncidentRequest request, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Developer, ct) is { } denied) return denied;
        var incident = await db.Incidents.FirstOrDefaultAsync(i => i.Id == id && i.ProjectId == projectId, ct);
        if (incident is null) return NotFound();

        IncidentStatus? status = null;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (!Enum.TryParse<IncidentStatus>(request.Status, true, out var parsed)) return Problem400("Unknown incident status.");
            status = parsed;
        }
        if (request.AssigneeId is not null &&
            !await db.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == request.AssigneeId && m.Role != ProjectRole.Viewer, ct))
            return Problem400("Assignee must be a developer or owner of this project.");

        var error = await incidents.ApplyManualUpdateAsync(incident, status, request.AssigneeId, request.ClearAssignee, request.RootCause, UserId, UserName, ct);
        if (error is not null) return Conflict(new ProblemDetails { Title = error });
        return await LoadDtoAsync(projectId, id, ct);
    }

    [HttpPost("{id:guid}/investigate")]
    public async Task<ActionResult<IncidentReportDto>> Investigate(Guid projectId, Guid id, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Developer, ct) is { } denied) return denied;
        var incident = await db.Incidents.FirstOrDefaultAsync(i => i.Id == id && i.ProjectId == projectId, ct);
        if (incident is null) return NotFound();
        var report = await investigation.InvestigateAsync(incident, UserId, ct);
        return new IncidentReportDto(report.Id, report.Kind, report.Model, report.Content, report.CreatedAt);
    }

    /// <summary>Downloadable investigation report. format=md (default) or json.</summary>
    [HttpGet("{id:guid}/report")]
    public async Task<IActionResult> Report(Guid projectId, Guid id, [FromQuery] string format = "md", CancellationToken ct = default)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        var incident = await db.Incidents.AsNoTracking().Include(i => i.Service).FirstOrDefaultAsync(i => i.Id == id && i.ProjectId == projectId, ct);
        if (incident is null) return NotFound();

        var detail = (await Get(projectId, id, ct)).Value;
        var from = incident.StartedAt.AddMinutes(-15);
        var to = (incident.ResolvedAt ?? DateTime.UtcNow).AddMinutes(5);
        var checks = await db.HealthChecks.AsNoTracking()
            .Where(c => c.ServiceId == incident.ServiceId && c.CheckedAt >= from && c.CheckedAt <= to)
            .Select(c => new { c.Success, c.Degraded, c.ResponseTimeMs }).ToListAsync(ct);
        var metrics = MetricsCalculator.Compute(checks.Select(c => (c.Success, c.Degraded, c.ResponseTimeMs)).ToList());
        var logs = await db.Logs.AsNoTracking()
            .Where(l => l.ProjectId == projectId && l.ServiceId == incident.ServiceId && l.Timestamp >= from && l.Timestamp <= to)
            .OrderByDescending(l => l.Timestamp).Take(500).Select(l => new { l.Timestamp, l.Level, l.Message }).ToListAsync(ct);
        var analysis = LogAnalyzer.Analyze(logs.Select(l => (l.Timestamp, l.Level, l.Message)).ToList());
        var latest = detail?.Reports.FirstOrDefault();

        if (format.Equals("json", StringComparison.OrdinalIgnoreCase))
            return Ok(new { incident = detail, metrics, logPatterns = analysis.TopPatterns, hints = analysis.Hints });

        var markdown = ReportBuilder.BuildMarkdown(
            incident, incident.Service?.Name ?? "unknown", detail?.Incident.AssigneeName,
            (detail?.Events ?? []).Select(e => new ReportEventLine(e.At, e.Type, e.Message)).ToList(),
            metrics, analysis.TopPatterns, analysis.Hints, detail?.Parent?.Title,
            (detail?.Children ?? []).Select(c => $"{c.Title} ({c.ServiceName})").ToList(),
            latest is null ? null : new IncidentReport { Kind = latest.Kind, Model = latest.Model, Content = latest.Content, CreatedAt = latest.CreatedAt });

        return File(Encoding.UTF8.GetBytes(markdown), "text/markdown; charset=utf-8", $"incident-{incident.Id.ToString()[..8]}-report.md");
    }
}
