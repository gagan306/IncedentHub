using System.Security.Claims;
using IncidentHub.Api.Common;
using IncidentHub.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IncidentHub.Api.Features.StatusPages;

public static class StatusPageEndpoints
{
    public record SettingsRequest(string Name, string Slug, bool IsPublished, List<Guid>? ServiceIds);

    private static readonly int[] UptimeHours = [24, 168, 2160];

    public static RouteGroupBuilder MapStatusPageEndpoints(this IEndpointRouteBuilder app)
    {
        var org = app.MapGroup("/api/organizations").RequireAuthorization();
        org.MapGet("/{id:guid}/status-page", GetSettingsAsync);
        org.MapPut("/{id:guid}/status-page", SaveSettingsAsync);

        var publicGroup = app.MapGroup("/api/public/status");
        publicGroup.MapGet("/{slug}", GetPublicPageAsync);
        publicGroup.MapGet("/{slug}/incidents", GetPublicIncidentsAsync);

        return org;
    }

    // ---------- Organization settings ----------

    private static async Task<IResult> GetSettingsAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.CanAccessOrganization(principal, id, cancellationToken))
        {
            return Results.Forbid();
        }

        var page = await db.StatusPages
            .Include(p => p.Services)
            .FirstOrDefaultAsync(p => p.OrganizationId == id, cancellationToken);

        if (page is null)
        {
            return Results.Ok(new
            {
                id = (Guid?)null,
                name = "",
                slug = "",
                isPublished = false,
                serviceIds = Array.Empty<Guid>(),
                updatedAt = (DateTimeOffset?)null,
            });
        }

        return Results.Ok(new
        {
            id = (Guid?)page.Id,
            page.Name,
            page.Slug,
            page.IsPublished,
            ServiceIds = page.Services.OrderBy(s => s.DisplayOrder).Select(s => s.ServiceId).ToList(),
            UpdatedAt = (DateTimeOffset?)page.UpdatedAt,
        });
    }

    private static async Task<IResult> SaveSettingsAsync(
        Guid id,
        SettingsRequest request,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.IsOrganizationOwner(id, principal.GetUserId(), cancellationToken) && !principal.IsPlatformManager())
        {
            return Results.Forbid();
        }

        var name = (request.Name ?? "").Trim();
        var slug = (request.Slug ?? "").Trim().ToLowerInvariant();

        if (name.Length is < 2 or > 200)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name must be 2 to 200 characters."] });
        }

        if (slug.Length is < 2 or > 100 || !slug.All(c => char.IsLetterOrDigit(c) || c is '-' or '_'))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["slug"] = ["Slug must be 2 to 100 characters using letters, numbers, - or _."] });
        }

        if (await db.StatusPages.AnyAsync(p => p.Slug == slug && p.OrganizationId != id, cancellationToken))
        {
            return Results.Conflict(new { message = "This public slug is already used." });
        }

        var serviceIds = request.ServiceIds?.Distinct().ToList() ?? [];
        var validServices = await db.Services.CountAsync(s => serviceIds.Contains(s.Id) && s.OrganizationId == id, cancellationToken);
        if (validServices != serviceIds.Count)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["serviceIds"] = ["Every service must belong to this organization."] });
        }

        var page = await db.StatusPages
            .Include(p => p.Services)
            .FirstOrDefaultAsync(p => p.OrganizationId == id, cancellationToken);

        if (page is null)
        {
            page = new StatusPage { OrganizationId = id };
            db.StatusPages.Add(page);
        }

        page.Name = name;
        page.Slug = slug;
        page.IsPublished = request.IsPublished;
        page.UpdatedAt = DateTimeOffset.UtcNow;

        db.StatusPageServices.RemoveRange(page.Services);
        page.Services = serviceIds
            .Select((serviceId, index) => new StatusPageService
            {
                StatusPageId = page.Id,
                ServiceId = serviceId,
                DisplayOrder = index,
            })
            .ToList();

        db.AddAudit(principal, "status_page.updated", "StatusPage", page.Id, id,
            request.IsPublished ? $"Published status page /{slug}" : $"Updated status page /{slug}");

        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    // ---------- Public page ----------

    private static async Task<IResult> GetPublicPageAsync(
        string slug,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var page = await db.StatusPages
            .Include(p => p.Organization)
            .Include(p => p.Services)
            .ThenInclude(s => s.Service)
            .FirstOrDefaultAsync(p => p.Slug == slug && p.IsPublished, cancellationToken);

        if (page is null)
        {
            return Results.NotFound();
        }

        var organizationId = page.OrganizationId;
        var services = page.Services
            .Where(link => link.Service is not null)
            .OrderBy(link => link.DisplayOrder)
            .Select(link => link.Service!)
            .ToList();

        var serviceIds = services.Select(s => s.Id).ToList();
        var monitors = await db.Monitors
            .Where(m => serviceIds.Contains(m.ServiceId) && !m.IsArchived)
            .Select(m => new { m.Id, m.ServiceId })
            .ToListAsync(cancellationToken);

        var monitorIds = monitors.Select(m => m.Id).ToList();
        var monitorToService = monitors.ToDictionary(m => m.Id, m => m.ServiceId);

        var uptime = new Dictionary<int, Dictionary<Guid, (int Total, int Ok)>>();
        foreach (var hours in UptimeHours)
        {
            uptime[hours] = await CountByServiceAsync(db, monitorIds, monitorToService, hours, cancellationToken);
        }

        var history = await HistoryByServiceAsync(db, monitorIds, monitorToService, cancellationToken);

        var activeIncidents = await db.Incidents
            .Where(i => i.OrganizationId == organizationId && i.Status != IncidentStatus.Resolved)
            .OrderByDescending(i => i.StartedAt)
            .Select(i => new
            {
                i.Id,
                i.Title,
                i.Severity,
                i.Status,
                i.StartedAt,
                i.UpdatedAt,
                Services = i.Services.Select(s => s.Service!.Name).ToList(),
            })
            .ToListAsync(cancellationToken);

        var activeIds = activeIncidents.Select(i => i.Id).ToList();
        var publicUpdates = await db.IncidentUpdates
            .Where(u => activeIds.Contains(u.IncidentId) && u.Visibility == UpdateVisibility.Public)
            .OrderBy(u => u.CreatedAt)
            .Select(u => new { u.IncidentId, u.Message, u.CreatedAt })
            .ToListAsync(cancellationToken);

        var lastUpdateAt = publicUpdates.Count == 0 ? (DateTimeOffset?)null : publicUpdates.Max(u => u.CreatedAt);
        var lastUpdatedAt = new[] { page.UpdatedAt, lastUpdateAt ?? page.UpdatedAt }.Max();

        var groups = services
            .GroupBy(s => string.IsNullOrWhiteSpace(s.GroupName) ? "Services" : s.GroupName!)
            .OrderBy(g => g.Key)
            .Select(g => new
            {
                name = g.Key,
                services = g.Select(service => new
                {
                    id = service.Id,
                    name = service.Name,
                    status = service.CurrentStatus.ToString(),
                    uptime = UptimeHours.ToDictionary(
                        hours => hours,
                        hours =>
                        {
                            var counts = uptime[hours].GetValueOrDefault(service.Id);
                            return counts.Total == 0 ? (double?)null : Math.Round(100.0 * counts.Ok / counts.Total, 2);
                        }),
                    history = history.GetValueOrDefault(service.Id) ?? [],
                }).ToList(),
            })
            .ToList();

        return Results.Ok(new
        {
            organizationName = page.Organization?.Name ?? "Organization",
            name = page.Name,
            slug = page.Slug,
            overallStatus = OverallStatus(services.Select(s => s.CurrentStatus).ToList()),
            lastUpdatedAt,
            groups,
            activeIncidents = activeIncidents.Select(incident => new
            {
                incident.Id,
                incident.Title,
                incident.Severity,
                incident.Status,
                incident.StartedAt,
                incident.UpdatedAt,
                incident.Services,
                updates = publicUpdates
                    .Where(u => u.IncidentId == incident.Id)
                    .Select(u => new { u.Message, u.CreatedAt })
                    .ToList(),
            }),
        });
    }

    private static async Task<IResult> GetPublicIncidentsAsync(
        string slug,
        AppDbContext db,
        CancellationToken cancellationToken,
        int page = 1)
    {
        var statusPage = await db.StatusPages
            .FirstOrDefaultAsync(p => p.Slug == slug && p.IsPublished, cancellationToken);

        if (statusPage is null)
        {
            return Results.NotFound();
        }

        page = Math.Max(1, page);
        const int pageSize = 10;

        var query = db.Incidents
            .Where(i => i.OrganizationId == statusPage.OrganizationId && i.Status == IncidentStatus.Resolved);

        var total = await query.CountAsync(cancellationToken);
        var incidents = await query
            .OrderByDescending(i => i.ResolvedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(i => new
            {
                i.Id,
                i.Title,
                i.Severity,
                i.Status,
                i.StartedAt,
                i.ResolvedAt,
                Services = i.Services.Select(s => s.Service!.Name).ToList(),
            })
            .ToListAsync(cancellationToken);

        var ids = incidents.Select(i => i.Id).ToList();
        var updates = await db.IncidentUpdates
            .Where(u => ids.Contains(u.IncidentId) && u.Visibility == UpdateVisibility.Public)
            .OrderBy(u => u.CreatedAt)
            .Select(u => new { u.IncidentId, u.Message, u.CreatedAt })
            .ToListAsync(cancellationToken);

        return Results.Ok(new
        {
            items = incidents.Select(incident => new
            {
                incident.Id,
                incident.Title,
                incident.Severity,
                incident.Status,
                incident.StartedAt,
                incident.ResolvedAt,
                incident.Services,
                updates = updates
                    .Where(u => u.IncidentId == incident.Id)
                    .Select(u => new { u.Message, u.CreatedAt })
                    .ToList(),
            }),
            page,
            pageSize,
            total,
        });
    }

    // ---------- Helpers ----------

    private static async Task<Dictionary<Guid, (int Total, int Ok)>> CountByServiceAsync(
        AppDbContext db,
        List<Guid> monitorIds,
        Dictionary<Guid, Guid> monitorToService,
        int hours,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, (int Total, int Ok)>();
        if (monitorIds.Count == 0)
        {
            return result;
        }

        var from = DateTimeOffset.UtcNow.AddHours(-hours);
        var rows = await db.MonitorChecks
            .Where(c => monitorIds.Contains(c.MonitorId) && c.CheckedAt >= from)
            .GroupBy(c => c.MonitorId)
            .Select(g => new { MonitorId = g.Key, Total = g.Count(), Ok = g.Count(c => c.IsReachable) })
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            var serviceId = monitorToService[row.MonitorId];
            var current = result.GetValueOrDefault(serviceId);
            result[serviceId] = (current.Total + row.Total, current.Ok + row.Ok);
        }

        return result;
    }

    private static async Task<Dictionary<Guid, List<object>>> HistoryByServiceAsync(
        AppDbContext db,
        List<Guid> monitorIds,
        Dictionary<Guid, Guid> monitorToService,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, List<object>>();
        if (monitorIds.Count == 0)
        {
            return result;
        }

        var from = DateTimeOffset.UtcNow.AddHours(-24);
        var rows = await db.MonitorChecks
            .Where(c => monitorIds.Contains(c.MonitorId) && c.CheckedAt >= from)
            .Select(c => new { c.MonitorId, c.CheckedAt, c.IsReachable })
            .ToListAsync(cancellationToken);

        var grouped = rows
            .GroupBy(row => monitorToService[row.MonitorId])
            .ToDictionary(group => group.Key, group => group
                .GroupBy(row => new DateTimeOffset(
                    row.CheckedAt.UtcDateTime.Year, row.CheckedAt.UtcDateTime.Month, row.CheckedAt.UtcDateTime.Day,
                    row.CheckedAt.UtcDateTime.Hour, 0, 0, TimeSpan.Zero))
                .OrderBy(bucket => bucket.Key)
                .Select(bucket => (object)new
                {
                    startUtc = bucket.Key,
                    total = bucket.Count(),
                    successful = bucket.Count(row => row.IsReachable),
                })
                .ToList());

        return grouped;
    }

    private static string OverallStatus(IReadOnlyCollection<ServiceStatus> statuses)
    {
        if (statuses.Count == 0)
        {
            return ServiceStatus.Unknown.ToString();
        }

        if (statuses.Any(status => status == ServiceStatus.MajorOutage))
        {
            return ServiceStatus.MajorOutage.ToString();
        }

        if (statuses.Any(status => status is ServiceStatus.PartialOutage or ServiceStatus.Degraded))
        {
            return ServiceStatus.PartialOutage.ToString();
        }

        if (statuses.Any(status => status == ServiceStatus.Maintenance))
        {
            return ServiceStatus.Maintenance.ToString();
        }

        if (statuses.All(status => status == ServiceStatus.Operational))
        {
            return ServiceStatus.Operational.ToString();
        }

        return ServiceStatus.Unknown.ToString();
    }
}
