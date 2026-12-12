using System.Security.Claims;
using IncidentIQ.Data;
using IncidentIQ.Domain;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Security;

/// <summary>Central project-level authorization. Returns null when the user has no access (callers answer 404 to avoid leaking existence).</summary>
public class ProjectAccess(AppDbContext db)
{
    public async Task<ProjectRole?> GetRoleAsync(Guid projectId, ClaimsPrincipal user, CancellationToken ct = default)
    {
        if (user.IsAdmin())
            return await db.Projects.AnyAsync(p => p.Id == projectId, ct) ? ProjectRole.Owner : null;

        var userId = user.GetUserId();
        var role = await db.ProjectMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId && m.UserId == userId)
            .Select(m => (ProjectRole?)m.Role)
            .FirstOrDefaultAsync(ct);
        return Cap(role, user);
    }

    /// <summary>A global Viewer can never exceed read-only access, whatever their project membership says.</summary>
    public static ProjectRole? Cap(ProjectRole? role, ClaimsPrincipal user)
    {
        if (role is null) return null;
        var privileged = user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Developer);
        return privileged ? role : ProjectRole.Viewer;
    }
}
