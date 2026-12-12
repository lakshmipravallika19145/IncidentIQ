using IncidentIQ.Contracts;
using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Security;
using IncidentIQ.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Controllers;

/// <summary>Log ingestion for monitored applications. Authenticated with a project API key (X-API-Key header), not a user JWT.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/ingest")]
[EnableRateLimiting("ingest")]
public class IngestController(AppDbContext db, ApiKeyService keys) : ControllerBase
{
    public record IngestResult(int Accepted, int Rejected);

    [HttpPost("logs")]
    public async Task<ActionResult<IngestResult>> Single(IngestLogRequest request, CancellationToken ct)
    {
        var identity = await keys.ValidateAsync(Request.Headers["X-API-Key"].FirstOrDefault(), ct);
        if (identity is null) return Unauthorized(new ProblemDetails { Title = "Invalid or revoked API key." });
        return await StoreAsync(identity.ProjectId, [request], ct);
    }

    [HttpPost("logs/batch")]
    public async Task<ActionResult<IngestResult>> Batch(IngestBatchRequest request, CancellationToken ct)
    {
        var identity = await keys.ValidateAsync(Request.Headers["X-API-Key"].FirstOrDefault(), ct);
        if (identity is null) return Unauthorized(new ProblemDetails { Title = "Invalid or revoked API key." });
        return await StoreAsync(identity.ProjectId, request.Logs, ct);
    }

    private async Task<ActionResult<IngestResult>> StoreAsync(Guid projectId, List<IngestLogRequest> items, CancellationToken ct)
    {
        var services = await db.Services.AsNoTracking().Where(s => s.ProjectId == projectId).Select(s => new { s.Id, s.Name }).ToListAsync(ct);
        var now = DateTime.UtcNow;
        var accepted = new List<LogEntry>();
        var rejected = 0;

        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Message) || !TryParseLevel(item.Level, out var level)) { rejected++; continue; }

            Guid? serviceId = null;
            if (item.ServiceId is { } sid)
            {
                if (services.All(s => s.Id != sid)) { rejected++; continue; } // other project's service: never accepted
                serviceId = sid;
            }
            else if (!string.IsNullOrWhiteSpace(item.ServiceName))
                serviceId = services.FirstOrDefault(s => s.Name.Equals(item.ServiceName.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;

            var ts = item.Timestamp?.ToUniversalTime() ?? now;
            if (ts > now.AddMinutes(5) || ts < now.AddDays(-7)) ts = now;

            var message = Redactor.Redact(item.Message);
            if (message.Length > 4000) message = message[..4000];
            accepted.Add(new LogEntry { ProjectId = projectId, ServiceId = serviceId, Timestamp = ts, Level = level, Message = message, Source = item.Source?.Trim() });
        }

        if (accepted.Count > 0)
        {
            db.Logs.AddRange(accepted);
            await db.SaveChangesAsync(ct);
        }
        return new IngestResult(accepted.Count, rejected);
    }

    private static bool TryParseLevel(string? value, out LogSeverity level)
    {
        level = LogSeverity.Information;
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "debug" or "trace": level = LogSeverity.Debug; return true;
            case "info" or "information": level = LogSeverity.Information; return true;
            case "warn" or "warning": level = LogSeverity.Warning; return true;
            case "error" or "err": level = LogSeverity.Error; return true;
            case "critical" or "fatal": level = LogSeverity.Critical; return true;
            default: return false;
        }
    }
}
