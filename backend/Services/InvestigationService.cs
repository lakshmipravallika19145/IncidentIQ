using System.Text;
using System.Text.Json;
using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Monitoring;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Services;

public record InvestigationEvidence(
    object Incident, object Service, List<object> RecentChecks, List<object> Logs,
    List<LogPattern> LogPatterns, List<string> Hints, List<object> Related, ServiceMetrics Metrics);

/// <summary>Collects evidence for an incident and produces an AI (Groq) or rule-based investigation report.</summary>
public class InvestigationService(AppDbContext db, GroqInvestigator groq, ILogger<InvestigationService> log)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public async Task<IncidentReport> InvestigateAsync(Incident incident, string actorId, CancellationToken ct)
    {
        var evidence = await BuildEvidenceAsync(incident, ct);
        string kind = "heuristic", content;
        string? model = null;

        if (groq.IsConfigured)
        {
            try
            {
                content = await groq.AnalyzeAsync(JsonSerializer.Serialize(evidence, Json), ct);
                kind = "ai"; model = groq.Model;
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TaskCanceledException or JsonException)
            {
                log.LogWarning(ex, "Groq analysis failed for incident {IncidentId}; using rule-based fallback", incident.Id);
                content = "> AI analysis was unavailable, so this is a rule-based summary.\n\n" + BuildHeuristic(incident, evidence);
            }
        }
        else content = "> AI analysis is not configured (set `Groq__ApiKey`), so this is a rule-based summary.\n\n" + BuildHeuristic(incident, evidence);

        var report = new IncidentReport { IncidentId = incident.Id, Kind = kind, Model = model, Content = content, CreatedById = actorId };
        db.IncidentReports.Add(report);
        db.IncidentEvents.Add(new IncidentEvent { IncidentId = incident.Id, Type = "investigation", ActorId = actorId, Message = kind == "ai" ? "AI-assisted investigation generated." : "Rule-based investigation generated." });
        await db.SaveChangesAsync(ct);
        return report;
    }

    private async Task<InvestigationEvidence> BuildEvidenceAsync(Incident incident, CancellationToken ct)
    {
        var service = await db.Services.AsNoTracking().FirstAsync(s => s.Id == incident.ServiceId, ct);
        var from = incident.StartedAt.AddMinutes(-30);
        var to = (incident.ResolvedAt ?? DateTime.UtcNow).AddMinutes(10);

        var edges = await db.Dependencies.AsNoTracking().Where(d => d.Service!.ProjectId == incident.ProjectId)
            .Select(d => new { d.ServiceId, d.DependsOnServiceId }).ToListAsync(ct);
        var upstream = DependencyGraph.Reachable(edges.Select(e => (e.ServiceId, e.DependsOnServiceId)), service.Id).ToList();
        var scope = upstream.Append(service.Id).ToList();

        var checks = await db.HealthChecks.AsNoTracking()
            .Where(c => c.ServiceId == service.Id && c.CheckedAt >= from && c.CheckedAt <= to)
            .OrderByDescending(c => c.CheckedAt).Take(60).ToListAsync(ct);

        var logs = await db.Logs.AsNoTracking()
            .Where(l => l.ProjectId == incident.ProjectId && l.ServiceId != null && scope.Contains(l.ServiceId.Value) && l.Timestamp >= from && l.Timestamp <= to)
            .OrderByDescending(l => l.Timestamp).Take(200).ToListAsync(ct);

        var analysis = LogAnalyzer.Analyze(logs.Select(l => (l.Timestamp, l.Level, l.Message)).ToList());

        var relatedIncidents = await db.Incidents.AsNoTracking().Include(i => i.Service)
            .Where(i => i.ProjectId == incident.ProjectId && (i.Id == incident.ParentIncidentId || i.ParentIncidentId == incident.Id))
            .ToListAsync(ct);
        var upstreamServices = await db.Services.AsNoTracking().Where(s => upstream.Contains(s.Id)).ToListAsync(ct);

        var related = new List<object>();
        related.AddRange(relatedIncidents.Select(i => (object)new { relation = i.Id == incident.ParentIncidentId ? "parent (likely root cause)" : "child (downstream effect)", title = i.Title, service = i.Service?.Name, severity = i.Severity.ToString(), status = i.Status.ToString(), startedAt = i.StartedAt }));
        related.AddRange(upstreamServices.Select(s => (object)new { relation = "upstream dependency", name = s.Name, status = s.Status.ToString() }));

        var metrics = MetricsCalculator.Compute(checks.Select(c => (c.Success, c.Degraded, c.ResponseTimeMs)).ToList());

        return new InvestigationEvidence(
            new { incident.Title, severity = incident.Severity.ToString(), status = incident.Status.ToString(), incident.StartedAt, incident.ResolvedAt, incident.DetectionReason },
            new { service.Name, service.Url, expectedStatus = service.ExpectedStatusCode, latencyThresholdMs = service.LatencyThresholdMs, status = service.Status.ToString() },
            checks.Select((c, i) => (object)new { index = i, at = c.CheckedAt, c.StatusCode, ms = c.ResponseTimeMs, c.Success, c.Degraded, error = c.Error }).ToList(),
            logs.Take(80).Select((l, i) => (object)new { index = i, at = l.Timestamp, level = l.Level.ToString(), service = l.ServiceId, message = Trim(Redactor.Redact(l.Message), 400) }).ToList(),
            analysis.TopPatterns, analysis.Hints, related, metrics);
    }

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max] + "…";

    private static string BuildHeuristic(Incident incident, InvestigationEvidence e)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## Summary");
        sb.AppendLine($"{incident.Title} ({incident.Severity}). {incident.DetectionReason}");
        sb.AppendLine();
        sb.AppendLine("## Observations");
        sb.AppendLine($"- {e.Metrics.TotalChecks} checks in the incident window: {e.Metrics.UptimePercent}% successful, avg latency {e.Metrics.AvgResponseMs} ms, p95 {e.Metrics.P95ResponseMs} ms.");
        if (e.Related.Count > 0) sb.AppendLine($"- {e.Related.Count} related item(s): correlated incidents and/or upstream dependencies were also affected, suggesting a shared cause.");
        foreach (var p in e.LogPatterns.Take(3)) sb.AppendLine($"- Log pattern ×{p.Count}: `{p.Pattern}`");
        sb.AppendLine();
        sb.AppendLine("## Likely causes (hypotheses)");
        if (e.Hints.Count == 0) sb.AppendLine("- No known failure signature was found in the logs. Check recent deployments and configuration changes.");
        foreach (var h in e.Hints) sb.AppendLine($"- {h}");
        sb.AppendLine();
        sb.AppendLine("## Recommended next steps");
        sb.AppendLine("1. Review the incident timeline and compare with recent deploys.");
        sb.AppendLine("2. Inspect upstream dependencies listed above before debugging this service.");
        sb.AppendLine("3. Check error logs around the start time and confirm recovery after mitigation.");
        return sb.ToString();
    }
}
