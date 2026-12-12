using IncidentIQ.Contracts;
using IncidentIQ.Domain;
using IncidentIQ.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Controllers;

[Route("api/admin")]
[Authorize(Policy = Policies.AdminOnly)]
public class AdminController(UserManager<ApplicationUser> users, ProjectAccess access) : ApiBase(access)
{
    [HttpGet("users")]
    public async Task<ActionResult<List<AdminUserDto>>> Users(CancellationToken ct)
    {
        var all = await users.Users.AsNoTracking().OrderBy(u => u.Email).ToListAsync(ct);
        var result = new List<AdminUserDto>();
        foreach (var u in all)
            result.Add(new AdminUserDto(u.Id, u.Email ?? "", u.DisplayName, (await users.GetRolesAsync(u)).ToList(), u.CreatedAt,
                u.LockoutEnd.HasValue && u.LockoutEnd > DateTimeOffset.UtcNow));
        return result;
    }

    [HttpPut("users/{userId}/role")]
    public async Task<IActionResult> SetRole(string userId, SetRoleRequest request)
    {
        if (!Roles.All.Contains(request.Role)) return Problem400("Role must be Admin, Developer or Viewer.");
        if (userId == UserId && request.Role != Roles.Admin) return Problem400("You cannot remove your own admin role.");
        var user = await users.FindByIdAsync(userId);
        if (user is null) return NotFound();
        var current = (await users.GetRolesAsync(user)).ToList();
        await users.RemoveFromRolesAsync(user, current);
        await users.AddToRoleAsync(user, request.Role);
        return NoContent();
    }
}
