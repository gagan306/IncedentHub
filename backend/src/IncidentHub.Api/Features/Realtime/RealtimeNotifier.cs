using Microsoft.AspNetCore.SignalR;

namespace IncidentHub.Api.Features.Realtime;

/// <summary>Sends small change events to the organization groups.</summary>
public sealed class RealtimeNotifier(IHubContext<RealtimeHub> hub)
{
    public Task IncidentChangedAsync(Guid organizationId, Guid incidentId, string change)
    {
        return hub.Clients.Group(RealtimeHub.GroupName(organizationId))
            .SendAsync("incidentChanged", new { incidentId, change, at = DateTimeOffset.UtcNow });
    }

    public Task MonitorChangedAsync(Guid organizationId, Guid monitorId, string monitorStatus, string serviceStatus)
    {
        return hub.Clients.Group(RealtimeHub.GroupName(organizationId))
            .SendAsync("monitorChanged", new { monitorId, monitorStatus, serviceStatus, at = DateTimeOffset.UtcNow });
    }
}
