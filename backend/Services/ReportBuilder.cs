using System.Text;
using IncidentIQ.Domain;

namespace IncidentIQ.Services;

public record ReportEventLine(DateTime At, string Type, string Message);

/// <summary>Renders the downloadable incident investigation report (Markdown).</summary>
public static class ReportBuilder
{
    public static string BuildMarkdown(Incident incident, string serviceName, string? assignee, IReadOnlyList<ReportEventLine> events,
        ServiceMetrics metrics, IReadOnlyList<LogPattern> patterns, IReadOnlyList<string> hints,
        string? parentTitle, IReadOnlyList<string> childTitles, IncidentReport? investigation)
    {
        var end = incident.ResolvedAt ?? DateTime.UtcNow;
        var duration = end - incident.StartedAt;
        var sb = new StringBuilder();
        sb.AppendLine($"# Incident report: {incident.Title}");
        sb.AppendLine();
        sb.AppendLine($"- **Incident ID:** {incident.Id}");
        sb.AppendLine($"- **Service:** {serviceName}");
        sb.AppendLine($"- **Severity:** {incident.Severity}");
        sb.AppendLine($"- **Status:** {incident.Status}");
        sb.AppendLine($"- **Started:** {incident.StartedAt:u}");
        sb.AppendLine($"- **Resolved:** {(incident.ResolvedAt.HasValue ? incident.ResolvedAt.Value.ToString("u") : "ongoing")}");
        sb.AppendLine($"- **Duration:** {FormatDuration(duration)}{(incident.ResolvedAt.HasValue ? "" : " (so far)")}");
        sb.AppendLine($"- **Assignee:** {assignee ?? "unassigned"}");
        sb.AppendLine($"- **Detection:** {incident.DetectionReason ?? "n/a"}");
        sb.AppendLine();

        sb.AppendLine("## Impact");
        sb.AppendLine($"During the incident window the service had {metrics.TotalChecks} recorded checks with {metrics.UptimePercent}% success ({metrics.ErrorRatePercent}% errors), average latency {metrics.AvgResponseMs} ms and p95 {metrics.P95ResponseMs} ms.");
        sb.AppendLine();

        if (parentTitle is not null || childTitles.Count > 0)
        {
            sb.AppendLine("## Correlated incidents");
            if (parentTitle is not null) sb.AppendLine($"- Likely downstream of: **{parentTitle}**");
            foreach (var c in childTitles) sb.AppendLine($"- Downstream effect: {c}");
            sb.AppendLine();
        }

        sb.AppendLine("## Timeline");
        foreach (var e in events.OrderBy(e => e.At)) sb.AppendLine($"- `{e.At:u}` [{e.Type}] {e.Message}");
        sb.AppendLine();

        sb.AppendLine("## Log analysis");
        if (patterns.Count == 0) sb.AppendLine("No warning/error logs were ingested for this window.");
        foreach (var p in patterns) sb.AppendLine($"- ×{p.Count} ({p.Level}) `{p.Pattern}`");
        foreach (var h in hints) sb.AppendLine($"- Hint: {h}");
        sb.AppendLine();

        sb.AppendLine("## Root cause");
        sb.AppendLine(string.IsNullOrWhiteSpace(incident.RootCause) ? "_Not yet confirmed by the team._" : incident.RootCause);
        sb.AppendLine();

        if (investigation is not null)
        {
            sb.AppendLine($"## Automated investigation ({(investigation.Kind == "ai" ? $"AI-assisted, {investigation.Model}" : "rule-based")}, {investigation.CreatedAt:u})");
            sb.AppendLine(investigation.Content);
            sb.AppendLine();
            sb.AppendLine("_Automated findings are hypotheses to be verified by an engineer._");
        }
        return sb.ToString();
    }

    private static string FormatDuration(TimeSpan d) =>
        d.TotalHours >= 1 ? $"{(int)d.TotalHours}h {d.Minutes}m" : d.TotalMinutes >= 1 ? $"{(int)d.TotalMinutes}m {d.Seconds}s" : $"{d.Seconds}s";
}
