using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Services;

/// <summary>Persists in-app notifications for project developers/owners and pushes them over SignalR.</summary>
public class NotificationService(AppDbContext db, IHubContext<LiveHub> hub)
{
    public async Task NotifyProjectAsync(Guid projectId, string title, string message, string severity, Guid? incidentId, CancellationToken ct)
    {
        var recipients = await db.ProjectMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId && (m.Role == ProjectRole.Developer || m.Role == ProjectRole.Owner))
            .Select(m => m.UserId).ToListAsync(ct);
        if (recipients.Count == 0) return;

        var now = DateTime.UtcNow;
        var items = recipients.Select(uid => new Notification
        {
            UserId = uid, ProjectId = projectId, IncidentId = incidentId,
            Title = title, Message = message, Severity = severity, CreatedAt = now,
        }).ToList();
        db.Notifications.AddRange(items);
        await db.SaveChangesAsync(ct);

        await hub.Clients.Users(recipients).SendAsync("notification",
            new { projectId, incidentId, title, message, severity, createdAt = now }, ct);
    }
}

public static class AuditExtensions
{
    /// <summary>Queues an audit entry; the caller's SaveChanges persists it.</summary>
    public static void Audit(this AppDbContext db, Guid? projectId, string? actorId, string action, string? details = null) =>
        db.AuditLogs.Add(new AuditLog { ProjectId = projectId, ActorId = actorId, Action = action, Details = details });
}
