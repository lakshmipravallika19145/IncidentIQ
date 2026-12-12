using IncidentIQ.Contracts;
using IncidentIQ.Data;
using IncidentIQ.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Controllers;

[Route("api/notifications")]
public class NotificationsController(AppDbContext db, ProjectAccess access) : ApiBase(access)
{
    [HttpGet]
    public async Task<ActionResult<NotificationListDto>> List(CancellationToken ct)
    {
        var uid = UserId;
        var unread = await db.Notifications.CountAsync(n => n.UserId == uid && n.ReadAt == null, ct);
        var items = await db.Notifications.AsNoTracking().Where(n => n.UserId == uid).OrderByDescending(n => n.CreatedAt).Take(50)
            .Select(n => new NotificationDto(n.Id, n.ProjectId, n.IncidentId, n.Title, n.Message, n.Severity, n.CreatedAt, n.ReadAt != null)).ToListAsync(ct);
        return new NotificationListDto(unread, items);
    }

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken ct)
    {
        var uid = UserId;
        await db.Notifications.Where(n => n.Id == id && n.UserId == uid && n.ReadAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(n => n.ReadAt, DateTime.UtcNow), ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        var uid = UserId;
        await db.Notifications.Where(n => n.UserId == uid && n.ReadAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(n => n.ReadAt, DateTime.UtcNow), ct);
        return NoContent();
    }
}
