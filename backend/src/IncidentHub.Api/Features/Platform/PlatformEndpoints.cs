using IncidentHub.Api.Common;
using IncidentHub.Api.Data;
using IncidentHub.Api.Monitoring;
using Microsoft.EntityFrameworkCore;
using Monitor = IncidentHub.Api.Data.Monitor;

namespace IncidentHub.Api.Features.Platform;

public static class PlatformEndpoints
{
    public record OrganizationSummary(
        Guid Id, string Name, string Slug, int MemberCount, int ServiceCount, DateTimeOffset CreatedAt);

    public record CreateOrganizationRequest(string Name, string? Slug, string? OwnerEmail);

    public record ServiceRequest(string Name, string? Description, string? GroupName, bool IsPublic, Guid? OrganizationId);

    public record MonitorRequest(
        Guid ServiceId,
        string Name,
        string Url,
        string Method,
        int CheckIntervalSeconds,
        int TimeoutSeconds,
        int ExpectedStatusCode,
        int FailureThreshold,
        int RecoveryThreshold,
        bool IsEnabled);

    public record SettingsRequest(
        int MinCheckIntervalSeconds,
        int MaxCheckIntervalSeconds,
        int MinTimeoutSeconds,
        int MaxTimeoutSeconds);

    public static RouteGroupBuilder MapPlatformEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/platform")
            .RequireAuthorization(AuthExtensions.PlatformManagerPolicy);

        group.MapGet("/organizations", GetOrganizationsAsync);
        group.MapPost("/organizations", CreateOrganizationAsync);

        group.MapGet("/services", GetServicesAsync);
        group.MapPost("/services", CreateServiceAsync);
        group.MapPut("/services/{id:guid}", UpdateServiceAsync);
        group.MapDelete("/services/{id:guid}", DeleteServiceAsync);

        group.MapGet("/monitors", GetMonitorsAsync);
        group.MapPost("/monitors", CreateMonitorAsync);
        group.MapPut("/monitors/{id:guid}", UpdateMonitorAsync);
        group.MapPost("/monitors/{id:guid}/pause", PauseMonitorAsync);
        group.MapPost("/monitors/{id:guid}/resume", ResumeMonitorAsync);
        group.MapPost("/monitors/{id:guid}/archive", ArchiveMonitorAsync);

        group.MapGet("/settings", GetSettingsAsync);
        group.MapPut("/settings", UpdateSettingsAsync);
        group.MapGet("/worker-status", GetWorkerStatusAsync);
        group.MapGet("/audit", GetAuditAsync);
        group.MapGet("/notifications", GetNotificationsAsync);

        return group;
    }

    // ---------- Organizations ----------

    private static async Task<IResult> GetOrganizationsAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var organizations = await db.Organizations
            .OrderBy(o => o.Name)
            .Select(o => new OrganizationSummary(
                o.Id,
                o.Name,
                o.Slug,
                o.Members.Count,
                db.Services.Count(s => s.OrganizationId == o.Id),
                o.CreatedAt))
            .ToListAsync(cancellationToken);

        return Results.Ok(organizations);
    }

    private static async Task<IResult> CreateOrganizationAsync(
        CreateOrganizationRequest request,
        System.Security.Claims.ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var name = (request.Name ?? "").Trim();
        if (name.Length is < 2 or > 200)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name must be 2 to 200 characters."] });
        }

        var slug = MakeSlug(string.IsNullOrWhiteSpace(request.Slug) ? name : request.Slug);
        if (slug.Length == 0)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["slug"] = ["Slug must contain letters or numbers."] });
        }

        if (await db.Organizations.AnyAsync(o => o.Slug == slug, cancellationToken))
        {
            return Results.Conflict(new { message = "This slug is already used by another organization." });
        }

        User? owner = null;
        if (!string.IsNullOrWhiteSpace(request.OwnerEmail))
        {
            var ownerEmail = request.OwnerEmail.Trim().ToLowerInvariant();
            owner = await db.Users.FirstOrDefaultAsync(u => u.Email == ownerEmail, cancellationToken);
            if (owner is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["ownerEmail"] = ["No user with this email exists yet. Ask them to register first."] });
            }
        }

        var organization = new Organization { Name = name, Slug = slug };
        db.Organizations.Add(organization);

        if (owner is not null)
        {
            db.OrganizationMembers.Add(new OrganizationMember
            {
                OrganizationId = organization.Id,
                UserId = owner.Id,
                Role = OrganizationRole.Owner,
            });
        }

        db.AddAudit(principal, "organization.created", "Organization", organization.Id, organization.Id, $"Created {name}");
        await db.SaveChangesAsync(cancellationToken);

        return Results.Created($"/api/organizations/{organization.Id}", new { organization.Id, organization.Name, organization.Slug });
    }

    // ---------- Services ----------

    private static async Task<IResult> GetServicesAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var services = await db.Services
            .OrderBy(s => s.Name)
            .Select(s => new
            {
                s.Id,
                s.Name,
                s.Description,
                s.GroupName,
                s.IsPublic,
                s.CurrentStatus,
                s.OrganizationId,
                OrganizationName = s.Organization != null ? s.Organization.Name : null,
                Monitors = s.Monitors.OrderBy(m => m.Name).Select(m => new
                {
                    m.Id,
                    m.Name,
                    m.Url,
                    m.Method,
                    m.CheckIntervalSeconds,
                    m.TimeoutSeconds,
                    m.ExpectedStatusCode,
                    m.FailureThreshold,
                    m.RecoveryThreshold,
                    m.IsEnabled,
                    m.IsArchived,
                    m.Status,
                    m.LastCheckedAt,
                }).ToList(),
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(services);
    }

    private static async Task<IResult> CreateServiceAsync(
        ServiceRequest request,
        System.Security.Claims.ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var name = (request.Name ?? "").Trim();
        if (name.Length is < 2 or > 200)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name must be 2 to 200 characters."] });
        }

        if (request.OrganizationId is not null
            && !await db.Organizations.AnyAsync(o => o.Id == request.OrganizationId, cancellationToken))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["organizationId"] = ["Organization not found."] });
        }

        var service = new Service
        {
            Name = name,
            Description = request.Description?.Trim(),
            GroupName = request.GroupName?.Trim(),
            IsPublic = request.IsPublic,
            OrganizationId = request.OrganizationId,
        };

        db.Services.Add(service);
        db.AddAudit(principal, "service.created", "Service", service.Id, service.OrganizationId, $"Created {name}");
        await db.SaveChangesAsync(cancellationToken);

        return Results.Created($"/api/platform/services/{service.Id}", new { service.Id, service.Name });
    }

    private static async Task<IResult> UpdateServiceAsync(
        Guid id,
        ServiceRequest request,
        System.Security.Claims.ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var service = await db.Services.FindAsync([id], cancellationToken);
        if (service is null)
        {
            return Results.NotFound();
        }

        if (request.OrganizationId is not null
            && !await db.Organizations.AnyAsync(o => o.Id == request.OrganizationId, cancellationToken))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["organizationId"] = ["Organization not found."] });
        }

        service.Name = (request.Name ?? "").Trim();
        service.Description = request.Description?.Trim();
        service.GroupName = request.GroupName?.Trim();
        service.IsPublic = request.IsPublic;
        service.OrganizationId = request.OrganizationId;

        db.AddAudit(principal, "service.updated", "Service", service.Id, service.OrganizationId, $"Updated {service.Name}");
        await db.SaveChangesAsync(cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> DeleteServiceAsync(
        Guid id,
        System.Security.Claims.ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var service = await db.Services
            .Include(s => s.Monitors)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

        if (service is null)
        {
            return Results.NotFound();
        }

        var monitorIds = service.Monitors.Select(m => m.Id).ToList();
        var hasChecks = await db.MonitorChecks.AnyAsync(c => monitorIds.Contains(c.MonitorId), cancellationToken);
        if (hasChecks)
        {
            return Results.Conflict(new { message = "This service has check history. Archive its monitors instead of deleting it." });
        }

        db.Services.Remove(service);
        db.AddAudit(principal, "service.deleted", "Service", id, service.OrganizationId, $"Deleted {service.Name}");
        await db.SaveChangesAsync(cancellationToken);

        return Results.NoContent();
    }

    // ---------- Monitors ----------

    private static async Task<IResult> GetMonitorsAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var monitors = await db.Monitors
            .OrderBy(m => m.Name)
            .Select(m => new
            {
                m.Id,
                m.Name,
                m.Url,
                m.Method,
                m.CheckIntervalSeconds,
                m.TimeoutSeconds,
                m.ExpectedStatusCode,
                m.FailureThreshold,
                m.RecoveryThreshold,
                m.IsEnabled,
                m.IsArchived,
                m.Status,
                m.ConsecutiveFailures,
                m.ConsecutiveSuccesses,
                m.LastCheckedAt,
                m.ServiceId,
                ServiceName = m.Service!.Name,
                OrganizationId = m.Service!.OrganizationId,
                OrganizationName = m.Service!.Organization != null ? m.Service.Organization.Name : null,
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(monitors);
    }

    private static async Task<IResult> CreateMonitorAsync(
        MonitorRequest request,
        System.Security.Claims.ClaimsPrincipal principal,
        AppDbContext db,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var error = await ValidateMonitorAsync(request, db, configuration, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var monitor = new Monitor
        {
            ServiceId = request.ServiceId,
            Name = request.Name.Trim(),
            Url = request.Url.Trim(),
            Method = request.Method.ToUpperInvariant(),
            CheckIntervalSeconds = request.CheckIntervalSeconds,
            TimeoutSeconds = request.TimeoutSeconds,
            ExpectedStatusCode = request.ExpectedStatusCode,
            FailureThreshold = request.FailureThreshold,
            RecoveryThreshold = request.RecoveryThreshold,
            IsEnabled = request.IsEnabled,
        };

        db.Monitors.Add(monitor);
        var organizationId = await db.Services.Where(s => s.Id == request.ServiceId)
            .Select(s => s.OrganizationId).FirstAsync(cancellationToken);
        db.AddAudit(principal, "monitor.created", "Monitor", monitor.Id, organizationId, $"Created {monitor.Name}");
        await db.SaveChangesAsync(cancellationToken);

        return Results.Created($"/api/platform/monitors/{monitor.Id}", new { monitor.Id, monitor.Name });
    }

    private static async Task<IResult> UpdateMonitorAsync(
        Guid id,
        MonitorRequest request,
        System.Security.Claims.ClaimsPrincipal principal,
        AppDbContext db,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var monitor = await db.Monitors.FindAsync([id], cancellationToken);
        if (monitor is null)
        {
            return Results.NotFound();
        }

        var error = await ValidateMonitorAsync(request, db, configuration, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        monitor.ServiceId = request.ServiceId;
        monitor.Name = request.Name.Trim();
        monitor.Url = request.Url.Trim();
        monitor.Method = request.Method.ToUpperInvariant();
        monitor.CheckIntervalSeconds = request.CheckIntervalSeconds;
        monitor.TimeoutSeconds = request.TimeoutSeconds;
        monitor.ExpectedStatusCode = request.ExpectedStatusCode;
        monitor.FailureThreshold = request.FailureThreshold;
        monitor.RecoveryThreshold = request.RecoveryThreshold;
        monitor.IsEnabled = request.IsEnabled;

        db.AddAudit(principal, "monitor.updated", "Monitor", monitor.Id, null, $"Updated {monitor.Name}");
        await db.SaveChangesAsync(cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> PauseMonitorAsync(
        Guid id, System.Security.Claims.ClaimsPrincipal principal, AppDbContext db, CancellationToken cancellationToken)
    {
        return await SetEnabledAsync(id, false, principal, db, cancellationToken);
    }

    private static async Task<IResult> ResumeMonitorAsync(
        Guid id, System.Security.Claims.ClaimsPrincipal principal, AppDbContext db, CancellationToken cancellationToken)
    {
        return await SetEnabledAsync(id, true, principal, db, cancellationToken);
    }

    private static async Task<IResult> SetEnabledAsync(
        Guid id,
        bool enabled,
        System.Security.Claims.ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var monitor = await db.Monitors.FindAsync([id], cancellationToken);
        if (monitor is null)
        {
            return Results.NotFound();
        }

        monitor.IsEnabled = enabled;
        db.AddAudit(principal, enabled ? "monitor.resumed" : "monitor.paused", "Monitor", id, null, monitor.Name);
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ArchiveMonitorAsync(
        Guid id, System.Security.Claims.ClaimsPrincipal principal, AppDbContext db, CancellationToken cancellationToken)
    {
        var monitor = await db.Monitors.FindAsync([id], cancellationToken);
        if (monitor is null)
        {
            return Results.NotFound();
        }

        monitor.IsArchived = true;
        monitor.IsEnabled = false;
        db.AddAudit(principal, "monitor.archived", "Monitor", id, null, monitor.Name);
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult?> ValidateMonitorAsync(
        MonitorRequest request,
        AppDbContext db,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var name = (request.Name ?? "").Trim();
        if (name.Length is < 2 or > 200)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name must be 2 to 200 characters."] });
        }

        if (!await db.Services.AnyAsync(s => s.Id == request.ServiceId, cancellationToken))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["serviceId"] = ["Service not found."] });
        }

        var method = (request.Method ?? "").ToUpperInvariant();
        if (method is not ("GET" or "HEAD"))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["method"] = ["Only GET and HEAD are supported."] });
        }

        if (!SsrfGuard.TryValidateUrl(request.Url, AllowedPorts(configuration), out _, out var urlError))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["url"] = [urlError] });
        }

        var settings = await PlatformSettingsStore.GetAsync(db, cancellationToken);
        if (request.CheckIntervalSeconds < settings.MinCheckIntervalSeconds
            || request.CheckIntervalSeconds > settings.MaxCheckIntervalSeconds)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["checkIntervalSeconds"] = [$"Interval must be between {settings.MinCheckIntervalSeconds} and {settings.MaxCheckIntervalSeconds} seconds."],
            });
        }

        if (request.TimeoutSeconds < settings.MinTimeoutSeconds || request.TimeoutSeconds > settings.MaxTimeoutSeconds)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["timeoutSeconds"] = [$"Timeout must be between {settings.MinTimeoutSeconds} and {settings.MaxTimeoutSeconds} seconds."],
            });
        }

        if (request.ExpectedStatusCode is < 100 or > 599)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["expectedStatusCode"] = ["Expected status must be between 100 and 599."] });
        }

        if (request.FailureThreshold is < 1 or > 10 || request.RecoveryThreshold is < 1 or > 10)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["thresholds"] = ["Failure and recovery thresholds must be between 1 and 10."] });
        }

        return null;
    }

    // ---------- Settings, worker status, audit ----------

    private static async Task<IResult> GetSettingsAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        return Results.Ok(await PlatformSettingsStore.GetAsync(db, cancellationToken));
    }

    private static async Task<IResult> UpdateSettingsAsync(
        SettingsRequest request,
        System.Security.Claims.ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (request.MinCheckIntervalSeconds < 10
            || request.MaxCheckIntervalSeconds > 86_400
            || request.MinCheckIntervalSeconds >= request.MaxCheckIntervalSeconds)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["checkInterval"] = ["Check intervals must be at least 10 seconds, at most 86400, and min must be lower than max."],
            });
        }

        if (request.MinTimeoutSeconds < 1
            || request.MaxTimeoutSeconds > 120
            || request.MinTimeoutSeconds >= request.MaxTimeoutSeconds)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["timeout"] = ["Timeouts must be at least 1 second, at most 120, and min must be lower than max."],
            });
        }

        var settings = await PlatformSettingsStore.GetAsync(db, cancellationToken);
        settings.MinCheckIntervalSeconds = request.MinCheckIntervalSeconds;
        settings.MaxCheckIntervalSeconds = request.MaxCheckIntervalSeconds;
        settings.MinTimeoutSeconds = request.MinTimeoutSeconds;
        settings.MaxTimeoutSeconds = request.MaxTimeoutSeconds;
        settings.UpdatedAt = DateTimeOffset.UtcNow;

        db.AddAudit(principal, "settings.updated", "PlatformSettings", settings.Id, null, "Updated monitoring limits");
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetWorkerStatusAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var since = DateTimeOffset.UtcNow.AddHours(-1);
        var enabledMonitors = await db.Monitors.CountAsync(m => m.IsEnabled && !m.IsArchived, cancellationToken);
        var checksLastHour = await db.MonitorChecks.CountAsync(c => c.CheckedAt >= since, cancellationToken);
        var failedLastHour = await db.MonitorChecks.CountAsync(c => c.CheckedAt >= since && !c.IsReachable, cancellationToken);
        var lastCheckAt = await db.MonitorChecks
            .OrderByDescending(c => c.CheckedAt)
            .Select(c => (DateTimeOffset?)c.CheckedAt)
            .FirstOrDefaultAsync(cancellationToken);

        return Results.Ok(new
        {
            worker = "running in the API process",
            enabledMonitors,
            checksLastHour,
            failedLastHour,
            lastCheckAt,
        });
    }

    private static async Task<IResult> GetAuditAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var entries = await db.AuditLogs
            .OrderByDescending(a => a.CreatedAt)
            .Take(100)
            .Select(a => new
            {
                a.Id,
                a.Action,
                a.ResourceType,
                a.ResourceId,
                a.OrganizationId,
                a.Description,
                a.CreatedAt,
                ActorEmail = db.Users.Where(u => u.Id == a.ActorUserId).Select(u => u.Email).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(entries);
    }

    private static async Task<IResult> GetNotificationsAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var items = await db.EmailNotifications
            .OrderByDescending(n => n.CreatedAt)
            .Take(50)
            .Select(n => new
            {
                n.Id,
                n.RecipientEmail,
                n.Subject,
                n.Status,
                n.Attempts,
                n.LastError,
                n.CreatedAt,
                n.SentAt,
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(items);
    }

    public static List<int> AllowedPorts(IConfiguration configuration)
    {
        return configuration.GetSection("Monitoring:AllowedPorts").Get<int[]>() is { Length: > 0 } ports
            ? [.. ports]
            : [80, 443];
    }

    private static string MakeSlug(string value)
    {
        var chars = value.Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();
        var slug = new string(chars);
        while (slug.Contains("--"))
        {
            slug = slug.Replace("--", "-");
        }

        return slug.Trim('-');
    }
}
