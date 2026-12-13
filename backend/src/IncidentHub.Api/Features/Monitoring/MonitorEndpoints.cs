using System.Security.Claims;
using IncidentHub.Api.Common;
using IncidentHub.Api.Data;
using Microsoft.EntityFrameworkCore;
using Monitor = IncidentHub.Api.Data.Monitor;

namespace IncidentHub.Api.Features.Monitoring;

public static class MonitorEndpoints
{
    public record UptimeBucket(DateTimeOffset StartUtc, int Total, int Successful);

    public static RouteGroupBuilder MapMonitorEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/monitors").RequireAuthorization();
        group.MapGet("/{id:guid}", GetMonitorAsync);
        group.MapGet("/{id:guid}/checks", GetChecksAsync);
        group.MapGet("/{id:guid}/uptime", GetUptimeAsync);
        return group;
    }

    private static async Task<IResult> GetMonitorAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var (monitor, error) = await LoadAccessibleMonitorAsync(id, principal, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        return Results.Ok(new
        {
            monitor!.Id,
            monitor.Name,
            monitor.Url,
            monitor.Method,
            monitor.CheckIntervalSeconds,
            monitor.TimeoutSeconds,
            monitor.ExpectedStatusCode,
            monitor.FailureThreshold,
            monitor.RecoveryThreshold,
            monitor.IsEnabled,
            monitor.IsArchived,
            monitor.Status,
            monitor.ConsecutiveFailures,
            monitor.ConsecutiveSuccesses,
            monitor.LastCheckedAt,
            monitor.ServiceId,
            ServiceName = monitor.Service!.Name,
            OrganizationId = monitor.Service.OrganizationId,
            OrganizationName = monitor.Service.Organization?.Name,
        });
    }

    private static async Task<IResult> GetChecksAsync(
        Guid id,
        int page,
        int pageSize,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var error = await CheckAccessAsync(id, principal, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize == 0 ? 50 : pageSize, 10, 200);

        var query = db.MonitorChecks.Where(c => c.MonitorId == id);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(c => c.CheckedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new
            {
                c.Id,
                c.CheckedAt,
                c.IsReachable,
                c.HttpStatusCode,
                c.ResponseTimeMs,
                c.ErrorMessage,
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(new { items, page, pageSize, total });
    }

    private static async Task<IResult> GetUptimeAsync(
        Guid id,
        int hours,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var error = await CheckAccessAsync(id, principal, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        hours = hours <= 0 ? 24 : Math.Min(hours, 2160); // 90 days maximum
        var from = DateTimeOffset.UtcNow.AddHours(-hours);

        // Only two columns are loaded; older data is summarized later if needed.
        var checks = await db.MonitorChecks
            .Where(c => c.MonitorId == id && c.CheckedAt >= from)
            .Select(c => new { c.CheckedAt, c.IsReachable })
            .ToListAsync(cancellationToken);

        var bucketHours = hours <= 168 ? 1 : 24;
        var buckets = checks
            .GroupBy(c => FloorToBucket(c.CheckedAt, bucketHours))
            .OrderBy(g => g.Key)
            .Select(g => new UptimeBucket(g.Key, g.Count(), g.Count(c => c.IsReachable)))
            .ToList();

        var total = checks.Count;
        var successful = checks.Count(c => c.IsReachable);

        return Results.Ok(new
        {
            windowHours = hours,
            bucketHours,
            totalChecks = total,
            successfulChecks = successful,
            uptimePercent = total == 0 ? (double?)null : Math.Round(100.0 * successful / total, 2),
            buckets,
        });
    }

    private static DateTimeOffset FloorToBucket(DateTimeOffset value, int bucketHours)
    {
        var utc = value.UtcDateTime;
        var floored = bucketHours == 1
            ? new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, DateTimeKind.Utc)
            : new DateTime(utc.Year, utc.Month, utc.Day, 0, 0, 0, DateTimeKind.Utc);
        return new DateTimeOffset(floored);
    }

    /// <summary>
    /// A monitor is visible to platform managers and to members of the
    /// organization that owns its service. Platform-managed services are
    /// visible only to platform managers.
    /// </summary>
    private static async Task<IResult?> CheckAccessAsync(
        Guid monitorId,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var (_, error) = await LoadAccessibleMonitorAsync(monitorId, principal, db, cancellationToken);
        return error;
    }

    private static async Task<(Monitor? Monitor, IResult? Error)> LoadAccessibleMonitorAsync(
        Guid monitorId,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var monitor = await db.Monitors
            .Include(m => m.Service)
            .ThenInclude(s => s!.Organization)
            .FirstOrDefaultAsync(m => m.Id == monitorId, cancellationToken);

        if (monitor is null)
        {
            return (null, Results.NotFound());
        }

        if (principal.IsPlatformManager())
        {
            return (monitor, null);
        }

        if (monitor.Service?.OrganizationId is Guid organizationId
            && await db.FindMembership(organizationId, principal.GetUserId(), cancellationToken) is not null)
        {
            return (monitor, null);
        }

        return (null, Results.Forbid());
    }
}
