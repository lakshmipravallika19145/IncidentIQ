using IncidentIQ.Contracts;
using IncidentIQ.Domain;
using IncidentIQ.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IncidentIQ.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting("auth")]
public class AuthController(UserManager<ApplicationUser> users, TokenService tokens) : ControllerBase
{
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request)
    {
        var role = string.IsNullOrWhiteSpace(request.Role) ? Roles.Developer : request.Role.Trim();
        if (role is not (Roles.Developer or Roles.Viewer))
            return BadRequest(new ProblemDetails { Title = "Role must be Developer or Viewer." });

        var email = request.Email.Trim();
        var user = new ApplicationUser { UserName = email, Email = email, DisplayName = request.DisplayName?.Trim() ?? email.Split('@')[0] };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
            return BadRequest(new ProblemDetails { Title = string.Join(" ", result.Errors.Select(e => e.Description)) });

        await users.AddToRoleAsync(user, role);
        return Ok(await BuildAsync(user));
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null) return Unauthorized(new ProblemDetails { Title = "Invalid email or password." });
        if (await users.IsLockedOutAsync(user))
            return StatusCode(StatusCodes.Status423Locked, new ProblemDetails { Title = "Account temporarily locked after too many failed attempts." });

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);
            return Unauthorized(new ProblemDetails { Title = "Invalid email or password." });
        }
        await users.ResetAccessFailedCountAsync(user);
        return Ok(await BuildAsync(user));
    }

    [HttpGet("me"), Authorize]
    public async Task<ActionResult<UserDto>> Me()
    {
        var user = await users.FindByIdAsync(User.GetUserId());
        if (user is null) return Unauthorized();
        return Ok(new UserDto(user.Id, user.Email ?? "", user.DisplayName, (await users.GetRolesAsync(user)).ToList()));
    }

    private async Task<AuthResponse> BuildAsync(ApplicationUser user)
    {
        var roles = (await users.GetRolesAsync(user)).ToList();
        var (token, expires) = tokens.Create(user, roles);
        return new AuthResponse(token, expires, new UserDto(user.Id, user.Email ?? "", user.DisplayName, roles));
    }
}
