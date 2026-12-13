using IncidentHub.Api.Common;
using IncidentHub.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace IncidentHub.Api.Features.Realtime;

/// <summary>
/// Live connection for signed-in users. A connection can only join the
/// group of an organization the user belongs to (or any, for a platform
/// manager). Public visitors do not use this hub.
/// </summary>
[Authorize]
public sealed class RealtimeHub(AppDbContext db) : Hub
{
    public static string GroupName(Guid organizationId) => $"org-{organizationId}";

    public async Task JoinOrganization(Guid organizationId)
    {
        var user = Context.User!;
        var allowed = user.IsPlatformManager()
            || await db.FindMembership(organizationId, user.GetUserId(), CancellationToken.None) is not null;

        if (!allowed)
        {
            throw new HubException("You are not a member of this organization.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(organizationId));
    }

    public Task LeaveOrganization(Guid organizationId)
    {
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(organizationId));
    }
}
