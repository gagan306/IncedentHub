using System.Security.Claims;
using IncidentHub.Api.Common;
using IncidentHub.Api.Data;
using IncidentHub.Api.Features.Notifications;
using Microsoft.EntityFrameworkCore;

namespace IncidentHub.Api.Features.Incidents;

public static class IncidentEndpoints
{
    public record CreateIncidentRequest(
        Guid OrganizationId,
        string Title,
        string Description,
        string Severity,
        Guid? CommanderUserId,
        List<Guid>? ServiceIds);

    public record UpdateIncidentRequest(
        string Title,
        string Description,
        string Severity,
        List<Guid>? ServiceIds);

    public record StatusRequest(string Status);
    public record CommanderRequest(Guid? UserId);
    public record UpdateRequest(string Message, string Visibility);

    public static RouteGroupBuilder MapIncidentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/incidents").RequireAuthorization();

        group.MapGet("", GetIncidentsAsync);
        group.MapPost("", CreateIncidentAsync);
        group.MapGet("/{id:guid}", GetIncidentAsync);
        group.MapPatch("/{id:guid}", UpdateIncidentAsync);
        group.MapPatch("/{id:guid}/status", ChangeStatusAsync);
        group.MapPatch("/{id:guid}/commander", AssignCommanderAsync);
        group.MapGet("/{id:guid}/updates", GetUpdatesAsync);
        group.MapPost("/{id:guid}/updates", AddUpdateAsync);
        group.MapGet("/{id:guid}/timeline", GetTimelineAsync);

        return group;
    }

    // ---------- Read ----------

    private static async Task<IResult> GetIncidentsAsync(
        Guid organizationId,
        string? status,
        string? severity,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken,
        int page = 1)
    {
        if (!await db.CanAccessOrganization(principal, organizationId, cancellationToken))
        {
            return Results.Forbid();
        }

        var query = db.Incidents.Where(i => i.OrganizationId == organizationId);

        if (Enum.TryParse<IncidentStatus>(status, true, out var parsedStatus))
        {
            query = query.Where(i => i.Status == parsedStatus);
        }

        if (Enum.TryParse<IncidentSeverity>(severity, true, out var parsedSeverity))
        {
            query = query.Where(i => i.Severity == parsedSeverity);
        }

        page = Math.Max(1, page);
        const int pageSize = 20;
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(i => i.StartedAt)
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
                CommanderName = db.Users.Where(u => u.Id == i.CommanderUserId).Select(u => u.DisplayName).FirstOrDefault(),
                Services = i.Services.Select(s => s.Service!.Name).ToList(),
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(new { items, page, pageSize, total });
    }

    private static async Task<IResult> GetIncidentAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var (incident, error) = await LoadIncidentAsync(id, principal, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var commanderName = incident!.CommanderUserId is null
            ? null
            : await db.Users.Where(u => u.Id == incident.CommanderUserId).Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken);

        var updates = await db.IncidentUpdates
            .Where(u => u.IncidentId == id)
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new
            {
                u.Id,
                u.Message,
                u.Visibility,
                u.CreatedAt,
                AuthorName = db.Users.Where(user => user.Id == u.AuthorUserId).Select(user => user.DisplayName).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(new
        {
            incident.Id,
            incident.OrganizationId,
            OrganizationName = incident.Organization?.Name,
            incident.Title,
            incident.Description,
            incident.Severity,
            incident.Status,
            incident.CommanderUserId,
            CommanderName = commanderName,
            incident.StartedAt,
            incident.ResolvedAt,
            incident.CreatedAt,
            incident.UpdatedAt,
            Services = await db.IncidentServices
                .Where(s => s.IncidentId == id)
                .Select(s => new { s.ServiceId, s.Service!.Name })
                .ToListAsync(cancellationToken),
            Updates = updates,
        });
    }

    private static async Task<IResult> GetUpdatesAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var (_, error) = await LoadIncidentAsync(id, principal, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var updates = await db.IncidentUpdates
            .Where(u => u.IncidentId == id)
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new
            {
                u.Id,
                u.Message,
                u.Visibility,
                u.CreatedAt,
                AuthorName = db.Users.Where(user => user.Id == u.AuthorUserId).Select(user => user.DisplayName).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(updates);
    }

    private static async Task<IResult> GetTimelineAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var (_, error) = await LoadIncidentAsync(id, principal, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var timeline = await db.IncidentTimeline
            .Where(t => t.IncidentId == id)
            .OrderBy(t => t.CreatedAt)
            .Select(t => new
            {
                t.Id,
                t.EventType,
                t.Description,
                t.CreatedAt,
                ActorName = db.Users.Where(u => u.Id == t.ActorUserId).Select(u => u.DisplayName).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(timeline);
    }

    // ---------- Write ----------

    private static async Task<IResult> CreateIncidentAsync(
        CreateIncidentRequest request,
        ClaimsPrincipal principal,
        AppDbContext db,
        IncidentNotificationService notifications,
        CancellationToken cancellationToken)
    {
        if (!await db.CanAccessOrganization(principal, request.OrganizationId, cancellationToken))
        {
            return Results.Forbid();
        }

        var validation = await ValidateAsync(
            request.OrganizationId, request.Title, request.Description, request.Severity,
            request.CommanderUserId, request.ServiceIds, db, cancellationToken);
        if (validation is not null)
        {
            return validation;
        }

        if (!Enum.TryParse<IncidentSeverity>(request.Severity, true, out var severity))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["severity"] = ["Severity must be Minor, Major or Critical."] });
        }

        var incident = new Incident
        {
            OrganizationId = request.OrganizationId,
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            Severity = severity,
            CommanderUserId = request.CommanderUserId,
        };

        db.Incidents.Add(incident);

        foreach (var serviceId in request.ServiceIds?.Distinct() ?? [])
        {
            db.IncidentServices.Add(new IncidentService { IncidentId = incident.Id, ServiceId = serviceId });
        }

        db.IncidentTimeline.Add(new IncidentTimeline
        {
            IncidentId = incident.Id,
            ActorUserId = principal.GetUserId(),
            EventType = "incident.created",
            Description = $"Incident reported with severity {severity}.",
        });

        db.AddAudit(principal, "incident.created", "Incident", incident.Id, incident.OrganizationId, incident.Title);
        await db.SaveChangesAsync(cancellationToken);

        await notifications.NotifyAsync(
            db, incident, "created", "A new incident was reported.", emailMembers: true, cancellationToken);

        return Results.Created($"/api/incidents/{incident.Id}", new { incident.Id });
    }

    private static async Task<IResult> UpdateIncidentAsync(
        Guid id,
        UpdateIncidentRequest request,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var (incident, error) = await LoadIncidentAsync(id, principal, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var validation = await ValidateAsync(
            incident!.OrganizationId, request.Title, request.Description, request.Severity,
            null, request.ServiceIds, db, cancellationToken);
        if (validation is not null)
        {
            return validation;
        }

        if (!Enum.TryParse<IncidentSeverity>(request.Severity, true, out var severity))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["severity"] = ["Severity must be Minor, Major or Critical."] });
        }

        incident.Title = request.Title.Trim();
        incident.Description = request.Description.Trim();
        incident.Severity = severity;
        incident.UpdatedAt = DateTimeOffset.UtcNow;

        var existing = await db.IncidentServices.Where(s => s.IncidentId == id).ToListAsync(cancellationToken);
        db.IncidentServices.RemoveRange(existing);
        foreach (var serviceId in request.ServiceIds?.Distinct() ?? [])
        {
            db.IncidentServices.Add(new IncidentService { IncidentId = id, ServiceId = serviceId });
        }

        db.IncidentTimeline.Add(new IncidentTimeline
        {
            IncidentId = id,
            ActorUserId = principal.GetUserId(),
            EventType = "incident.updated",
            Description = "Incident details were updated.",
        });

        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ChangeStatusAsync(
        Guid id,
        StatusRequest request,
        ClaimsPrincipal principal,
        AppDbContext db,
        IncidentNotificationService notifications,
        CancellationToken cancellationToken)
    {
        var (incident, error) = await LoadIncidentAsync(id, principal, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (!Enum.TryParse<IncidentStatus>(request.Status, true, out var status))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["Unknown incident status."] });
        }

        if (incident!.Status == status)
        {
            return Results.Conflict(new { message = "The incident already has this status." });
        }

        var previous = incident.Status;
        incident.Status = status;
        incident.UpdatedAt = DateTimeOffset.UtcNow;
        incident.ResolvedAt = status == IncidentStatus.Resolved ? DateTimeOffset.UtcNow : null;

        db.IncidentTimeline.Add(new IncidentTimeline
        {
            IncidentId = id,
            ActorUserId = principal.GetUserId(),
            EventType = "incident.status_changed",
            Description = $"Status changed from {previous} to {status}.",
        });

        db.AddAudit(principal, "incident.status_changed", "Incident", id, incident.OrganizationId, $"{incident.Title}: {previous} → {status}");
        await db.SaveChangesAsync(cancellationToken);

        await notifications.NotifyAsync(
            db, incident, $"status-{status}", $"Status changed from {previous} to {status}.", emailMembers: true, cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> AssignCommanderAsync(
        Guid id,
        CommanderRequest request,
        ClaimsPrincipal principal,
        AppDbContext db,
        IncidentNotificationService notifications,
        CancellationToken cancellationToken)
    {
        var (incident, error) = await LoadIncidentAsync(id, principal, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (request.UserId is not null
            && await db.FindMembership(incident!.OrganizationId, request.UserId.Value, cancellationToken) is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["userId"] = ["The commander must be a member of this organization."] });
        }

        incident!.CommanderUserId = request.UserId;
        incident.UpdatedAt = DateTimeOffset.UtcNow;

        db.IncidentTimeline.Add(new IncidentTimeline
        {
            IncidentId = id,
            ActorUserId = principal.GetUserId(),
            EventType = "incident.commander_changed",
            Description = request.UserId is null ? "Incident commander was unassigned." : "A new incident commander was assigned.",
        });

        await db.SaveChangesAsync(cancellationToken);

        await notifications.NotifyAsync(
            db, incident, $"commander-{incident.CommanderUserId}", "The incident commander changed.", emailMembers: false, cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> AddUpdateAsync(
        Guid id,
        UpdateRequest request,
        ClaimsPrincipal principal,
        AppDbContext db,
        IncidentNotificationService notifications,
        CancellationToken cancellationToken)
    {
        var (incident, error) = await LoadIncidentAsync(id, principal, db, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var message = (request.Message ?? "").Trim();
        if (message.Length is < 1 or > 5000)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["message"] = ["Update must be 1 to 5000 characters."] });
        }

        if (!Enum.TryParse<UpdateVisibility>(request.Visibility, true, out var visibility))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["visibility"] = ["Visibility must be Internal or Public."] });
        }

        var incidentUpdate = new IncidentUpdate
        {
            IncidentId = id,
            AuthorUserId = principal.GetUserId(),
            Message = message,
            Visibility = visibility,
        };
        db.IncidentUpdates.Add(incidentUpdate);

        incident!.UpdatedAt = DateTimeOffset.UtcNow;
        db.IncidentTimeline.Add(new IncidentTimeline
        {
            IncidentId = id,
            ActorUserId = principal.GetUserId(),
            EventType = visibility == UpdateVisibility.Public ? "incident.public_update" : "incident.internal_update",
            Description = visibility == UpdateVisibility.Public ? "A public update was posted." : "An internal note was added.",
        });

        await db.SaveChangesAsync(cancellationToken);

        await notifications.NotifyAsync(
            db,
            incident,
            $"update-{incidentUpdate.Id}",
            visibility == UpdateVisibility.Public ? message : "An internal note was added.",
            emailMembers: visibility == UpdateVisibility.Public,
            cancellationToken);

        return Results.Created($"/api/incidents/{id}/updates", new { message = "Update saved." });
    }

    // ---------- Helpers ----------

    private static async Task<(Incident? Incident, IResult? Error)> LoadIncidentAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var incident = await db.Incidents
            .Include(i => i.Organization)
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (incident is null)
        {
            return (null, Results.NotFound());
        }

        if (principal.IsPlatformManager()
            || await db.FindMembership(incident.OrganizationId, principal.GetUserId(), cancellationToken) is not null)
        {
            return (incident, null);
        }

        return (null, Results.Forbid());
    }

    private static async Task<IResult?> ValidateAsync(
        Guid organizationId,
        string? title,
        string? description,
        string? severity,
        Guid? commanderUserId,
        List<Guid>? serviceIds,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        if ((title ?? "").Trim().Length is < 3 or > 200)
        {
            errors["title"] = ["Title must be 3 to 200 characters."];
        }

        if ((description ?? "").Trim().Length is < 1 or > 5000)
        {
            errors["description"] = ["Description must be 1 to 5000 characters."];
        }

        if (!Enum.TryParse<IncidentSeverity>(severity, true, out _))
        {
            errors["severity"] = ["Severity must be Minor, Major or Critical."];
        }

        if (commanderUserId is not null
            && await db.FindMembership(organizationId, commanderUserId.Value, cancellationToken) is null)
        {
            errors["commanderUserId"] = ["The commander must be a member of this organization."];
        }

        if (serviceIds is { Count: > 0 })
        {
            var validCount = await db.Services.CountAsync(
                s => serviceIds.Contains(s.Id) && s.OrganizationId == organizationId, cancellationToken);
            if (validCount != serviceIds.Distinct().Count())
            {
                errors["serviceIds"] = ["Every affected service must belong to this organization."];
            }
        }

        return errors.Count > 0 ? Results.ValidationProblem(errors) : null;
    }
}
