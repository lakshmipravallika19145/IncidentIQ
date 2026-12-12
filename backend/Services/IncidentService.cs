using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Hubs;
using IncidentIQ.Monitoring;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Services;

/// <summary>Creates, escalates, correlates and resolves incidents.</summary>
public class IncidentService(AppDbContext db, NotificationService notifications, IHubContext<LiveHub> hub, ILogger<IncidentService> log)
{
    public async Task HandleTransitionAsync(MonitoredService s, Transition transition, CheckOutcome outcome, CancellationToken ct)
    {
        switch (transition)
        {
            case Transition.BecameDown:
            case Transition.BecameDegraded:
                await OpenOrEscalateAsync(s, outcome, null, ct);
                break;
            case Transition.Recovered:
                await ResolveAutomaticallyAsync(s, ct);
                break;
        }
    }

    /// <summary>Re-opens detection when a service is still unhealthy but its incident was resolved manually.</summary>
    public async Task EnsureOpenAsync(MonitoredService s, CheckOutcome outcome, CancellationToken ct)
    {
        var exists = await db.Incidents.AnyAsync(i => i.ServiceId == s.Id && i.ResolvedAt == null, ct);
        if (!exists)
            await OpenOrEscalateAsync(s, outcome, "Service is still unhealthy after its previous incident was resolved manually.", ct);
    }

    private static string TitleFor(MonitoredService s) => $"{s.Name} is {(s.Status == ServiceStatus.Down ? "down" : "degraded")}";

    private async Task OpenOrEscalateAsync(MonitoredService s, CheckOutcome o, string? reasonOverride, CancellationToken ct)
    {
        var down = s.Status == ServiceStatus.Down;
        var severity = down ? IncidentSeverity.Critical : IncidentSeverity.Medium;
        var reason = reasonOverride ?? (down
            ? $"{s.FailureThreshold} consecutive failed checks. Last result: {o.Describe()}"
            : $"{s.FailureThreshold} consecutive checks slower than {s.LatencyThresholdMs} ms. Last: {o.LatencyMs} ms");

        var existing = await db.Incidents.FirstOrDefaultAsync(i => i.ServiceId == s.Id && i.ResolvedAt == null, ct);
        if (existing is not null)
        {
            if (severity > existing.Severity)
            {
                existing.Severity = severity;
                existing.Title = TitleFor(s);
                existing.DetectionReason = reason;
                db.IncidentEvents.Add(new IncidentEvent { IncidentId = existing.Id, Type = "escalated", Message = $"Escalated to {severity}: {reason}" });
                await db.SaveChangesAsync(ct);
                await hub.Clients.Group(LiveHub.Group(s.ProjectId)).SendAsync("incident.updated", new { id = existing.Id, serviceId = s.Id, severity = severity.ToString() }, ct);
            }
            return;
        }

        var edges = await db.Dependencies.AsNoTracking()
            .Where(d => d.Service!.ProjectId == s.ProjectId)
            .Select(d => new { d.ServiceId, d.DependsOnServiceId }).ToListAsync(ct);

        // Upstream correlation: is something this service depends on already failing?
        var upstream = DependencyGraph.Reachable(edges.Select(e => (e.ServiceId, e.DependsOnServiceId)), s.Id).ToList();
        Incident? parent = null;
        if (upstream.Count > 0)
            parent = await db.Incidents.Include(i => i.Service)
                .Where(i => upstream.Contains(i.ServiceId) && i.ResolvedAt == null)
                .OrderBy(i => i.StartedAt).FirstOrDefaultAsync(ct);
        Guid? rootId = parent is null ? null : parent.ParentIncidentId ?? parent.Id;

        var incident = new Incident
        {
            ProjectId = s.ProjectId, ServiceId = s.Id, Title = TitleFor(s), Severity = severity,
            Status = IncidentStatus.Open, DetectionReason = reason, ParentIncidentId = rootId,
        };
        db.Incidents.Add(incident);
        db.IncidentEvents.Add(new IncidentEvent { IncidentId = incident.Id, Type = "detected", Message = "Automatic detection: " + reason });
        if (parent is not null)
            db.IncidentEvents.Add(new IncidentEvent
            {
                IncidentId = incident.Id, Type = "correlated",
                Message = $"Correlated with upstream incident \"{parent.Title}\" ({parent.Service?.Name}). Likely a downstream effect.",
            });

        // Downstream correlation: already-open incidents of dependents become children of this root.
        var effectiveRoot = rootId ?? incident.Id;
        var downstream = DependencyGraph.Reachable(edges.Select(e => (e.DependsOnServiceId, e.ServiceId)), s.Id).ToList();
        if (downstream.Count > 0)
        {
            var children = await db.Incidents
                .Where(i => downstream.Contains(i.ServiceId) && i.ResolvedAt == null && i.ParentIncidentId == null && i.Id != effectiveRoot)
                .ToListAsync(ct);
            foreach (var c in children)
            {
                c.ParentIncidentId = effectiveRoot;
                db.IncidentEvents.Add(new IncidentEvent
                {
                    IncidentId = c.Id, Type = "correlated",
                    Message = $"Correlated: upstream service {s.Name} is failing (\"{incident.Title}\"). This incident is likely a downstream effect.",
                });
            }
        }

        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex)
        {
            // Another instance opened an incident for this service first (unique index on unresolved incidents).
            log.LogWarning(ex, "Incident for service {ServiceId} was already opened concurrently", s.Id);
            return;
        }

        if (rootId is null)
            await notifications.NotifyProjectAsync(s.ProjectId, incident.Title, reason, severity.ToString().ToLowerInvariant(), incident.Id, ct);

        await hub.Clients.Group(LiveHub.Group(s.ProjectId)).SendAsync("incident.opened",
            new { id = incident.Id, serviceId = s.Id, title = incident.Title, severity = severity.ToString(), parentIncidentId = rootId }, ct);
    }

    private async Task ResolveAutomaticallyAsync(MonitoredService s, CancellationToken ct)
    {
        var incident = await db.Incidents.FirstOrDefaultAsync(i => i.ServiceId == s.Id && i.ResolvedAt == null, ct);
        if (incident is null) return;

        incident.Status = IncidentStatus.Resolved;
        incident.ResolvedAt = DateTime.UtcNow;
        db.IncidentEvents.Add(new IncidentEvent
        {
            IncidentId = incident.Id, Type = "recovered",
            Message = $"Automatic recovery after {s.RecoveryThreshold} consecutive healthy checks.",
        });
        await db.SaveChangesAsync(ct);

        if (incident.ParentIncidentId is null)
            await notifications.NotifyProjectAsync(s.ProjectId, $"{s.Name} recovered", "The service passed its recovery checks.", "success", incident.Id, ct);

        await hub.Clients.Group(LiveHub.Group(s.ProjectId)).SendAsync("incident.resolved",
            new { id = incident.Id, serviceId = s.Id, title = incident.Title }, ct);
    }

    /// <summary>Applies a manual status/assignee/root-cause change. Returns an error message when the change is invalid.</summary>
    public async Task<string?> ApplyManualUpdateAsync(Incident incident, IncidentStatus? status, string? assigneeId, bool clearAssignee,
        string? rootCause, string actorId, string actorName, CancellationToken ct)
    {
        if (status is { } to && to != incident.Status)
        {
            if (!IncidentWorkflow.CanTransition(incident.Status, to))
                return $"Cannot move an incident from {incident.Status} to {to}.";

            if (incident.Status == IncidentStatus.Resolved && to == IncidentStatus.Investigating)
            {
                var other = await db.Incidents.AnyAsync(i => i.ServiceId == incident.ServiceId && i.ResolvedAt == null && i.Id != incident.Id, ct);
                if (other) return "Another incident is already active for this service.";
                incident.ResolvedAt = null;
            }
            if (to == IncidentStatus.Acknowledged) incident.AcknowledgedAt ??= DateTime.UtcNow;
            if (to == IncidentStatus.Resolved) incident.ResolvedAt = DateTime.UtcNow;

            db.IncidentEvents.Add(new IncidentEvent
            {
                IncidentId = incident.Id, Type = "status", ActorId = actorId,
                Message = $"{actorName} changed status from {incident.Status} to {to}.",
            });
            incident.Status = to;
        }

        if (clearAssignee && incident.AssigneeId is not null)
        {
            db.IncidentEvents.Add(new IncidentEvent { IncidentId = incident.Id, Type = "assignment", ActorId = actorId, Message = $"{actorName} unassigned the incident." });
            incident.AssigneeId = null;
        }
        else if (assigneeId is not null && assigneeId != incident.AssigneeId)
        {
            var name = await db.Users.Where(u => u.Id == assigneeId).Select(u => u.DisplayName != "" ? u.DisplayName : u.Email).FirstOrDefaultAsync(ct);
            db.IncidentEvents.Add(new IncidentEvent { IncidentId = incident.Id, Type = "assignment", ActorId = actorId, Message = $"{actorName} assigned the incident to {name}." });
            incident.AssigneeId = assigneeId;
        }

        if (rootCause is not null && rootCause != incident.RootCause)
        {
            incident.RootCause = string.IsNullOrWhiteSpace(rootCause) ? null : rootCause.Trim();
            db.IncidentEvents.Add(new IncidentEvent { IncidentId = incident.Id, Type = "root-cause", ActorId = actorId, Message = $"{actorName} updated the root cause." });
        }

        db.Audit(incident.ProjectId, actorId, "incident.update", $"Incident {incident.Id} -> {incident.Status}");
        await db.SaveChangesAsync(ct);
        await hub.Clients.Group(LiveHub.Group(incident.ProjectId)).SendAsync("incident.updated",
            new { id = incident.Id, serviceId = incident.ServiceId, status = incident.Status.ToString() }, ct);
        return null;
    }
}
