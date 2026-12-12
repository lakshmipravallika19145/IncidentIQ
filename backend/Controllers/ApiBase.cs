using IncidentIQ.Domain;
using IncidentIQ.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IncidentIQ.Controllers;

[ApiController]
[Authorize]
[Produces("application/json")]
public abstract class ApiBase(ProjectAccess access) : ControllerBase
{
    protected ProjectAccess Access { get; } = access;
    protected string UserId => User.GetUserId();
    protected string UserName => User.FindFirst("name")?.Value ?? User.FindFirst("email")?.Value ?? "A user";

    /// <summary>
    /// Returns null when the caller holds at least <paramref name="min"/> on the project; otherwise the response to send
    /// (404 when the project is not visible to them, 403 when their role is too low).
    /// </summary>
    protected async Task<ActionResult?> RequireAsync(Guid projectId, ProjectRole min, CancellationToken ct)
    {
        var role = await Access.GetRoleAsync(projectId, User, ct);
        if (role is null) return NotFound(new ProblemDetails { Title = "Project not found." });
        if (role < min) return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails { Title = "Your role does not allow this action." });
        return null;
    }

    protected ActionResult Problem400(string message) => BadRequest(new ProblemDetails { Title = message, Status = 400 });
}
