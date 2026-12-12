using IncidentIQ.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace IncidentIQ.Hubs;

/// <summary>Real-time channel. Clients must Subscribe to a project they can access before receiving its events.</summary>
[Authorize]
public class LiveHub(ProjectAccess access) : Hub
{
    public static string Group(Guid projectId) => $"project-{projectId}";

    public async Task Subscribe(Guid projectId)
    {
        var role = await access.GetRoleAsync(projectId, Context.User!, Context.ConnectionAborted);
        if (role is null) throw new HubException("Project not found.");
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(projectId));
    }

    public Task Unsubscribe(Guid projectId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(projectId));
}
