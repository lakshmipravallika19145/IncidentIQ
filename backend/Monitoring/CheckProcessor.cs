using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Hubs;
using IncidentIQ.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Monitoring;

/// <summary>Runs one check end to end: probe, persist history, update status, open/resolve incidents, broadcast.</summary>
public sealed class CheckProcessor(AppDbContext db, HealthCheckRunner runner, IncidentService incidents, IHubContext<LiveHub> hub)
{
    public async Task<HealthCheckResult?> RunAsync(Guid serviceId, string trigger, CancellationToken ct)
    {
        var s = await db.Services.FirstOrDefaultAsync(x => x.Id == serviceId, ct);
        if (s is null) return null;

        var outcome = await runner.ProbeAsync(s, ct);
        var verdict = HealthEvaluator.Classify(s, outcome);
        var now = DateTime.UtcNow;

        var result = new HealthCheckResult
        {
            ProjectId = s.ProjectId, ServiceId = s.Id, CheckedAt = now,
            StatusCode = outcome.StatusCode, ResponseTimeMs = outcome.LatencyMs,
            Success = verdict != Verdict.Failed, Degraded = verdict == Verdict.Slow,
            Error = outcome.Error, Trigger = trigger,
        };
        db.HealthChecks.Add(result);

        var transition = Transition.None;
        if (s.IsEnabled) transition = HealthEvaluator.Apply(s, verdict);
        s.LastCheckAt = now;
        s.LastStatusCode = outcome.StatusCode;
        s.LastResponseTimeMs = outcome.LatencyMs;
        s.NextCheckAt = now.AddSeconds(s.IntervalSeconds);
        s.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        if (s.IsEnabled)
        {
            if (transition != Transition.None)
                await incidents.HandleTransitionAsync(s, transition, outcome, ct);
            else if (verdict != Verdict.Healthy && s.Status is ServiceStatus.Down or ServiceStatus.Degraded)
                await incidents.EnsureOpenAsync(s, outcome, ct);
        }

        await hub.Clients.Group(LiveHub.Group(s.ProjectId)).SendAsync("check.completed", new
        {
            serviceId = s.Id, status = s.Status.ToString(), statusCode = outcome.StatusCode,
            responseTimeMs = outcome.LatencyMs, success = result.Success, checkedAt = now,
        }, ct);
        return result;
    }
}
