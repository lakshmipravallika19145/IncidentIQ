using IncidentIQ.Contracts;
using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Security;
using IncidentIQ.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Controllers;

[Route("api/projects")]
public class ProjectsController(AppDbContext db, ProjectAccess access, ApiKeyService apiKeys, JsonCache cache) : ApiBase(access)
{
    [HttpGet]
    public async Task<ActionResult<List<ProjectDto>>> List(CancellationToken ct)
    {
        var uid = UserId;
        var admin = User.IsAdmin();
        var rows = await db.Projects.AsNoTracking()
            .Where(p => admin || p.Members.Any(m => m.UserId == uid))
            .Select(p => new
            {
                p.Id, p.Name, p.Description, p.RetentionDays, p.CreatedAt,
                Role = p.Members.Where(m => m.UserId == uid).Select(m => (ProjectRole?)m.Role).FirstOrDefault(),
                ServiceCount = p.Services.Count,
                Open = db.Incidents.Count(i => i.ProjectId == p.Id && i.ResolvedAt == null),
            })
            .OrderBy(p => p.Name).ToListAsync(ct);

        return rows.Select(r =>
        {
            var role = admin ? ProjectRole.Owner : ProjectAccess.Cap(r.Role, User) ?? ProjectRole.Viewer;
            return new ProjectDto(r.Id, r.Name, r.Description, r.RetentionDays, r.CreatedAt, role.ToString(), r.ServiceCount, r.Open);
        }).ToList();
    }

    [HttpPost, Authorize(Policy = Policies.DeveloperOrAdmin)]
    public async Task<ActionResult<ProjectDto>> Create(ProjectRequest request, CancellationToken ct)
    {
        var project = new Project { Name = request.Name.Trim(), Description = request.Description?.Trim(), RetentionDays = request.RetentionDays, OwnerId = UserId };
        project.Members.Add(new ProjectMember { UserId = UserId, Role = ProjectRole.Owner });
        db.Projects.Add(project);
        db.Audit(project.Id, UserId, "project.create", project.Name);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { projectId = project.Id },
            new ProjectDto(project.Id, project.Name, project.Description, project.RetentionDays, project.CreatedAt, nameof(ProjectRole.Owner), 0, 0));
    }

    [HttpGet("{projectId:guid}")]
    public async Task<ActionResult<ProjectDto>> Get(Guid projectId, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        var role = await Access.GetRoleAsync(projectId, User, ct) ?? ProjectRole.Viewer;
        var p = await db.Projects.AsNoTracking().FirstAsync(x => x.Id == projectId, ct);
        return new ProjectDto(p.Id, p.Name, p.Description, p.RetentionDays, p.CreatedAt, role.ToString(),
            await db.Services.CountAsync(s => s.ProjectId == projectId, ct),
            await db.Incidents.CountAsync(i => i.ProjectId == projectId && i.ResolvedAt == null, ct));
    }

    [HttpPut("{projectId:guid}")]
    public async Task<ActionResult<ProjectDto>> Update(Guid projectId, ProjectRequest request, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Owner, ct) is { } denied) return denied;
        var p = await db.Projects.FirstAsync(x => x.Id == projectId, ct);
        p.Name = request.Name.Trim();
        p.Description = request.Description?.Trim();
        p.RetentionDays = request.RetentionDays;
        db.Audit(projectId, UserId, "project.update", p.Name);
        await db.SaveChangesAsync(ct);
        return await Get(projectId, ct);
    }

    [HttpDelete("{projectId:guid}")]
    public async Task<IActionResult> Delete(Guid projectId, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Owner, ct) is { } denied) return denied;
        // Rows without a database-level FK to the project are removed explicitly.
        await db.Logs.Where(l => l.ProjectId == projectId).ExecuteDeleteAsync(ct);
        await db.HealthChecks.Where(c => c.ProjectId == projectId).ExecuteDeleteAsync(ct);
        await db.Notifications.Where(n => n.ProjectId == projectId).ExecuteDeleteAsync(ct);
        await db.Projects.Where(p => p.Id == projectId).ExecuteDeleteAsync(ct);
        db.Audit(null, UserId, "project.delete", projectId.ToString());
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync(DashboardService.CacheKey(projectId), ct);
        return NoContent();
    }

    // ---------- Members ----------
    [HttpGet("{projectId:guid}/members")]
    public async Task<ActionResult<List<MemberDto>>> Members(Guid projectId, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Viewer, ct) is { } denied) return denied;
        var rows = await db.ProjectMembers.AsNoTracking().Where(m => m.ProjectId == projectId)
            .Select(m => new { m.UserId, Email = m.User!.Email ?? "", m.User.DisplayName, m.Role, m.AddedAt })
            .OrderBy(m => m.Email).ToListAsync(ct);
        return rows.Select(m => new MemberDto(m.UserId, m.Email, m.DisplayName, m.Role.ToString(), m.AddedAt)).ToList();
    }

    [HttpPost("{projectId:guid}/members")]
    public async Task<ActionResult<MemberDto>> AddMember(Guid projectId, MemberRequest request, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Owner, ct) is { } denied) return denied;
        if (!Enum.TryParse<ProjectRole>(request.Role, true, out var role)) return Problem400("Role must be Viewer, Developer or Owner.");
        var email = request.Email.Trim().ToUpperInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == email, ct);
        if (user is null) return Problem400("No registered user has that email address.");
        if (await db.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == user.Id, ct)) return Conflict(new ProblemDetails { Title = "User is already a member." });

        var member = new ProjectMember { ProjectId = projectId, UserId = user.Id, Role = role };
        db.ProjectMembers.Add(member);
        db.Audit(projectId, UserId, "member.add", $"{user.Email} as {role}");
        await db.SaveChangesAsync(ct);
        return new MemberDto(user.Id, user.Email ?? "", user.DisplayName, role.ToString(), member.AddedAt);
    }

    [HttpPut("{projectId:guid}/members/{userId}")]
    public async Task<IActionResult> UpdateMember(Guid projectId, string userId, UpdateMemberRequest request, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Owner, ct) is { } denied) return denied;
        if (!Enum.TryParse<ProjectRole>(request.Role, true, out var role)) return Problem400("Role must be Viewer, Developer or Owner.");
        var member = await db.ProjectMembers.FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == userId, ct);
        if (member is null) return NotFound();
        if (member.Role == ProjectRole.Owner && role != ProjectRole.Owner && !await HasOtherOwnerAsync(projectId, userId, ct))
            return Problem400("A project must keep at least one owner.");
        member.Role = role;
        db.Audit(projectId, UserId, "member.update", $"{userId} -> {role}");
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{projectId:guid}/members/{userId}")]
    public async Task<IActionResult> RemoveMember(Guid projectId, string userId, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Owner, ct) is { } denied) return denied;
        var member = await db.ProjectMembers.FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == userId, ct);
        if (member is null) return NotFound();
        if (member.Role == ProjectRole.Owner && !await HasOtherOwnerAsync(projectId, userId, ct))
            return Problem400("A project must keep at least one owner.");
        db.ProjectMembers.Remove(member);
        db.Audit(projectId, UserId, "member.remove", userId);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private Task<bool> HasOtherOwnerAsync(Guid projectId, string excludingUserId, CancellationToken ct) =>
        db.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId != excludingUserId && m.Role == ProjectRole.Owner, ct);

    // ---------- API keys ----------
    [HttpGet("{projectId:guid}/api-keys")]
    public async Task<ActionResult<List<ApiKeyDto>>> ApiKeys(Guid projectId, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Developer, ct) is { } denied) return denied;
        var keys = await db.ApiKeys.AsNoTracking().Where(k => k.ProjectId == projectId).OrderByDescending(k => k.CreatedAt).ToListAsync(ct);
        return keys.Select(k => k.ToDto()).ToList();
    }

    [HttpPost("{projectId:guid}/api-keys")]
    public async Task<ActionResult<ApiKeyCreatedDto>> CreateApiKey(Guid projectId, ApiKeyRequest request, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Owner, ct) is { } denied) return denied;
        if (await db.ApiKeys.CountAsync(k => k.ProjectId == projectId && k.RevokedAt == null, ct) >= 20)
            return Problem400("A project can have at most 20 active API keys.");
        var (full, prefix, hash) = ApiKeyService.Generate();
        var key = new ApiKey { ProjectId = projectId, Name = request.Name.Trim(), Prefix = prefix, KeyHash = hash, CreatedById = UserId };
        db.ApiKeys.Add(key);
        db.Audit(projectId, UserId, "apikey.create", key.Name);
        await db.SaveChangesAsync(ct);
        return new ApiKeyCreatedDto(key.ToDto(), full); // the plaintext key is shown exactly once
    }

    [HttpDelete("{projectId:guid}/api-keys/{keyId:guid}")]
    public async Task<IActionResult> RevokeApiKey(Guid projectId, Guid keyId, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Owner, ct) is { } denied) return denied;
        var key = await db.ApiKeys.FirstOrDefaultAsync(k => k.Id == keyId && k.ProjectId == projectId, ct);
        if (key is null) return NotFound();
        db.Audit(projectId, UserId, "apikey.revoke", key.Name);
        await apiKeys.RevokeAsync(key, ct);
        return NoContent();
    }

    [HttpGet("{projectId:guid}/audit")]
    public async Task<ActionResult<object>> Audit(Guid projectId, CancellationToken ct)
    {
        if (await RequireAsync(projectId, ProjectRole.Developer, ct) is { } denied) return denied;
        var rows = await (from a in db.AuditLogs.AsNoTracking().Where(a => a.ProjectId == projectId)
                          join u in db.Users on a.ActorId equals u.Id into gj
                          from u in gj.DefaultIfEmpty()
                          orderby a.At descending
                          select new { a.Id, a.At, a.Action, a.Details, Actor = u != null ? u.Email : null })
            .Take(200).ToListAsync(ct);
        return Ok(rows);
    }
}
