using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;

namespace IncidentIQ.Security;

public static class ClaimsExtensions
{
    public static string GetUserId(this ClaimsPrincipal user) =>
        user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("Authenticated user has no subject claim.");

    public static bool IsAdmin(this ClaimsPrincipal user) => user.IsInRole("Admin");
}

/// <summary>SignalR addresses users by the JWT "sub" claim (inbound claim mapping is disabled).</summary>
public class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) =>
        connection.User.FindFirstValue("sub") ?? connection.User.FindFirstValue(ClaimTypes.NameIdentifier);
}
