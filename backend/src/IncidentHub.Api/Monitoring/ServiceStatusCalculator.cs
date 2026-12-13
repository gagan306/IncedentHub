using IncidentHub.Api.Data;

namespace IncidentHub.Api.Monitoring;

public static class ServiceStatusCalculator
{
    /// <summary>
    /// Turns the state of a service's monitors into one service status.
    /// Any monitor down means a major outage. No checked monitors means unknown.
    /// </summary>
    public static ServiceStatus Calculate(IReadOnlyCollection<MonitorStatus> monitorStatuses)
    {
        if (monitorStatuses.Count == 0)
        {
            return ServiceStatus.Unknown;
        }

        if (monitorStatuses.Any(status => status == MonitorStatus.Down))
        {
            return ServiceStatus.MajorOutage;
        }

        if (monitorStatuses.All(status => status == MonitorStatus.Up))
        {
            return ServiceStatus.Operational;
        }

        if (monitorStatuses.Any(status => status == MonitorStatus.Up))
        {
            return ServiceStatus.Degraded;
        }

        return ServiceStatus.Unknown;
    }
}
