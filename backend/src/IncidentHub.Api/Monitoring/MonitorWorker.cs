using IncidentHub.Api.Data;
using IncidentHub.Api.Features.Realtime;
using Microsoft.EntityFrameworkCore;
using Monitor = IncidentHub.Api.Data.Monitor;

namespace IncidentHub.Api.Monitoring;

/// <summary>
/// Background worker that checks enabled endpoints on their schedule.
/// It runs inside the API process for now. A monitor is claimed by updating
/// LastCheckedAt before the check, so the same monitor is not checked twice
/// at the same time by this worker.
/// </summary>
public sealed class MonitorWorker(
    IServiceScopeFactory scopeFactory,
    MonitorChecker checker,
    RealtimeNotifier realtime,
    ILogger<MonitorWorker> logger) : BackgroundService
{
    private const int MaxChecksPerRound = 10;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Give the API a moment to finish starting.
        await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunDueChecksAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception error)
            {
                logger.LogError(error, "Monitoring round failed.");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    private async Task RunDueChecksAsync(CancellationToken cancellationToken)
    {
        Guid[] dueIds;

        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTimeOffset.UtcNow;

            dueIds = await db.Monitors
                .Where(m => m.IsEnabled && !m.IsArchived
                    && (m.LastCheckedAt == null
                        || m.LastCheckedAt < now.AddSeconds(-m.CheckIntervalSeconds)))
                .OrderBy(m => m.LastCheckedAt)
                .Take(MaxChecksPerRound)
                .Select(m => m.Id)
                .ToArrayAsync(cancellationToken);

            if (dueIds.Length == 0)
            {
                return;
            }

            // Claim the monitors before checking them.
            await db.Monitors
                .Where(m => dueIds.Contains(m.Id))
                .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.LastCheckedAt, now), cancellationToken);
        }

        foreach (var monitorId in dueIds)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var monitor = await db.Monitors
                    .Include(m => m.Service)
                    .FirstOrDefaultAsync(m => m.Id == monitorId, cancellationToken);

                if (monitor is null || !monitor.IsEnabled || monitor.IsArchived)
                {
                    continue;
                }

                var result = await checker.CheckAsync(monitor, cancellationToken);
                var checkedAt = DateTimeOffset.UtcNow;

                db.MonitorChecks.Add(new MonitorCheck
                {
                    MonitorId = monitor.Id,
                    CheckedAt = checkedAt,
                    IsReachable = result.Success,
                    HttpStatusCode = result.HttpStatusCode,
                    ResponseTimeMs = result.ResponseTimeMs,
                    ErrorMessage = result.ErrorMessage,
                });

                ApplyThresholds(monitor, result.Success);

                if (monitor.Service is not null)
                {
                    var statuses = await db.Monitors
                        .Where(m => m.ServiceId == monitor.ServiceId && !m.IsArchived)
                        .Select(m => m.Status)
                        .ToListAsync(cancellationToken);

                    monitor.Service.CurrentStatus = ServiceStatusCalculator.Calculate(statuses);
                }

                await db.SaveChangesAsync(cancellationToken);

                if (monitor.Service?.OrganizationId is Guid organizationId)
                {
                    await realtime.MonitorChangedAsync(
                        organizationId,
                        monitor.Id,
                        monitor.Status.ToString(),
                        monitor.Service.CurrentStatus.ToString());
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error)
            {
                logger.LogError(error, "Check failed for monitor {MonitorId}.", monitorId);
            }
        }
    }

    /// <summary>
    /// A single failure does not mark a monitor down. It needs
    /// FailureThreshold failures in a row. Recovery needs RecoveryThreshold
    /// successes in a row (the first success also recovers a new monitor).
    /// </summary>
    public static void ApplyThresholds(Monitor monitor, bool success)
    {
        if (success)
        {
            monitor.ConsecutiveSuccesses++;
            monitor.ConsecutiveFailures = 0;
            if (monitor.ConsecutiveSuccesses >= monitor.RecoveryThreshold || monitor.Status == MonitorStatus.Unknown)
            {
                monitor.Status = MonitorStatus.Up;
            }
        }
        else
        {
            monitor.ConsecutiveFailures++;
            monitor.ConsecutiveSuccesses = 0;
            if (monitor.ConsecutiveFailures >= monitor.FailureThreshold)
            {
                monitor.Status = MonitorStatus.Down;
            }
        }
    }
}
