using System.Security.Claims;
using System.Security.Cryptography;
using IncidentHub.Api.Common;
using IncidentHub.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IncidentHub.Api.Features.Organizations;

public static class OrganizationEndpoints
{
    public record UpdateOrganizationRequest(string Name, string Slug);
    public record InviteRequest(string Email, string Role);
    public record TransferOwnerRequest(Guid UserId, bool Confirm);

    public static RouteGroupBuilder MapOrganizationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/organizations").RequireAuthorization();

        group.MapGet("", GetMyOrganizationsAsync);
        group.MapGet("/{id:guid}", GetOrganizationAsync);
        group.MapPut("/{id:guid}", UpdateOrganizationAsync);

        group.MapGet("/{id:guid}/members", GetMembersAsync);
        group.MapDelete("/{id:guid}/members/{userId:guid}", RemoveMemberAsync);
        group.MapPut("/{id:guid}/owner", TransferOwnershipAsync);

        group.MapGet("/{id:guid}/invitations", GetInvitationsAsync);
        group.MapPost("/{id:guid}/invitations", CreateInvitationAsync);
        group.MapDelete("/{id:guid}/invitations/{invitationId:guid}", RevokeInvitationAsync);

        group.MapGet("/{id:guid}/services", GetServicesAsync);
        group.MapGet("/{id:guid}/overview", GetOverviewAsync);
        group.MapGet("/{id:guid}/audit", GetAuditAsync);

        var invitationGroup = app.MapGroup("/api/invitations");
        invitationGroup.MapGet("/{token}", GetInvitationPreviewAsync);
        invitationGroup.MapPost("/{token}/accept", AcceptInvitationAsync).RequireAuthorization();

        return group;
    }

    // ---------- Organization basics ----------

    private static async Task<IResult> GetMyOrganizationsAsync(
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        var organizations = await db.OrganizationMembers
            .Where(m => m.UserId == userId)
            .Join(db.Organizations, m => m.OrganizationId, o => o.Id, (m, o) => new
            {
                o.Id,
                o.Name,
                o.Slug,
                Role = m.Role.ToString(),
                MemberCount = o.Members.Count,
                ServiceCount = db.Services.Count(s => s.OrganizationId == o.Id),
            })
            .OrderBy(o => o.Name)
            .ToListAsync(cancellationToken);

        return Results.Ok(organizations);
    }

    private static async Task<IResult> GetOrganizationAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.CanAccessOrganization(principal, id, cancellationToken))
        {
            return Results.Forbid();
        }

        var organization = await db.Organizations.FindAsync([id], cancellationToken);
        if (organization is null)
        {
            return Results.NotFound();
        }

        var membership = await db.FindMembership(id, principal.GetUserId(), cancellationToken);
        return Results.Ok(new
        {
            organization.Id,
            organization.Name,
            organization.Slug,
            organization.CreatedAt,
            MyRole = principal.IsPlatformManager() ? "PlatformManager" : membership?.Role.ToString(),
        });
    }

    private static async Task<IResult> UpdateOrganizationAsync(
        Guid id,
        UpdateOrganizationRequest request,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.IsOrganizationOwner(id, principal.GetUserId(), cancellationToken) && !principal.IsPlatformManager())
        {
            return Results.Forbid();
        }

        var organization = await db.Organizations.FindAsync([id], cancellationToken);
        if (organization is null)
        {
            return Results.NotFound();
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

        if (await db.Organizations.AnyAsync(o => o.Slug == slug && o.Id != id, cancellationToken))
        {
            return Results.Conflict(new { message = "Another organization already uses this slug." });
        }

        organization.Name = name;
        organization.Slug = slug;
        db.AddAudit(principal, "organization.updated", "Organization", id, id, $"Updated {name}");
        await db.SaveChangesAsync(cancellationToken);

        return Results.NoContent();
    }

    // ---------- Members ----------

    private static async Task<IResult> GetMembersAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.CanAccessOrganization(principal, id, cancellationToken))
        {
            return Results.Forbid();
        }

        var members = await db.OrganizationMembers
            .Where(m => m.OrganizationId == id)
            .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new
            {
                u.Id,
                u.Email,
                u.DisplayName,
                Role = m.Role.ToString(),
                m.JoinedAt,
            })
            .OrderBy(m => m.Role)
            .ThenBy(m => m.DisplayName)
            .ToListAsync(cancellationToken);

        return Results.Ok(members);
    }

    private static async Task<IResult> RemoveMemberAsync(
        Guid id,
        Guid userId,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var actorId = principal.GetUserId();
        var isOwner = await db.IsOrganizationOwner(id, actorId, cancellationToken);
        var membership = await db.FindMembership(id, userId, cancellationToken);

        if (membership is null)
        {
            return Results.NotFound();
        }

        // Owners and platform managers can remove others. A member can leave.
        var removingSelf = userId == actorId;
        if (!isOwner && !principal.IsPlatformManager() && !removingSelf)
        {
            return Results.Forbid();
        }

        if (membership.Role == OrganizationRole.Owner)
        {
            return Results.Conflict(new { message = "Transfer ownership before removing the owner." });
        }

        db.OrganizationMembers.Remove(membership);
        db.AddAudit(principal, "organization.member_removed", "OrganizationMember", membership.Id, id, $"Removed user {userId}");
        await db.SaveChangesAsync(cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> TransferOwnershipAsync(
        Guid id,
        TransferOwnerRequest request,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.IsOrganizationOwner(id, principal.GetUserId(), cancellationToken))
        {
            return Results.Forbid();
        }

        if (!request.Confirm)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["confirm"] = ["Confirm the ownership transfer."] });
        }

        var target = await db.FindMembership(id, request.UserId, cancellationToken);
        if (target is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["userId"] = ["This user is not a member of the organization."] });
        }

        if (target.Role == OrganizationRole.Owner)
        {
            return Results.Conflict(new { message = "This user is already the owner." });
        }

        var current = await db.FindMembership(id, principal.GetUserId(), cancellationToken);
        if (current is not null)
        {
            current.Role = OrganizationRole.Member;
        }

        target.Role = OrganizationRole.Owner;
        db.AddAudit(principal, "organization.ownership_transferred", "OrganizationMember", target.Id, id, $"New owner {request.UserId}");
        await db.SaveChangesAsync(cancellationToken);

        return Results.NoContent();
    }

    // ---------- Invitations ----------

    private static async Task<IResult> CreateInvitationAsync(
        Guid id,
        InviteRequest request,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.IsOrganizationOwner(id, principal.GetUserId(), cancellationToken) && !principal.IsPlatformManager())
        {
            return Results.Forbid();
        }

        var email = (request.Email ?? "").Trim().ToLowerInvariant();
        if (email.Length is < 4 or > 320 || !System.Net.Mail.MailAddress.TryCreate(email, out _))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["Enter a valid email address."] });
        }

        if (!Enum.TryParse<OrganizationRole>(request.Role, true, out var role))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["role"] = ["Role must be Owner or Member."] });
        }

        var organization = await db.Organizations.FindAsync([id], cancellationToken);
        if (organization is null)
        {
            return Results.NotFound();
        }

        var existingUser = await db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (existingUser is not null
            && await db.OrganizationMembers.AnyAsync(m => m.OrganizationId == id && m.UserId == existingUser.Id, cancellationToken))
        {
            return Results.Conflict(new { message = "This user is already a member." });
        }

        var pending = await db.Invitations.AnyAsync(
            i => i.OrganizationId == id && i.Email == email && i.AcceptedAt == null && i.ExpiresAt > DateTimeOffset.UtcNow,
            cancellationToken);
        if (pending)
        {
            return Results.Conflict(new { message = "A pending invitation already exists for this email." });
        }

        var invitation = new Invitation
        {
            OrganizationId = id,
            Email = email,
            Role = role,
            Token = CreateToken(),
            InvitedByUserId = principal.GetUserId(),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(7),
        };

        db.Invitations.Add(invitation);
        db.AddAudit(principal, "organization.invitation_created", "Invitation", invitation.Id, id, $"Invited {email} as {role}");
        await db.SaveChangesAsync(cancellationToken);

        // No email service yet. The owner copies this link and sends it.
        return Results.Created($"/api/invitations/{invitation.Token}", new
        {
            invitation.Id,
            invitation.Email,
            Role = invitation.Role.ToString(),
            invitation.ExpiresAt,
            invitation.Token,
        });
    }

    private static async Task<IResult> GetInvitationsAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.IsOrganizationOwner(id, principal.GetUserId(), cancellationToken) && !principal.IsPlatformManager())
        {
            return Results.Forbid();
        }

        var invitations = await db.Invitations
            .Where(i => i.OrganizationId == id)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new
            {
                i.Id,
                i.Email,
                Role = i.Role.ToString(),
                i.Token,
                i.ExpiresAt,
                i.AcceptedAt,
                i.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(invitations);
    }

    private static async Task<IResult> RevokeInvitationAsync(
        Guid id,
        Guid invitationId,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.IsOrganizationOwner(id, principal.GetUserId(), cancellationToken) && !principal.IsPlatformManager())
        {
            return Results.Forbid();
        }

        var invitation = await db.Invitations.FirstOrDefaultAsync(
            i => i.Id == invitationId && i.OrganizationId == id, cancellationToken);

        if (invitation is null)
        {
            return Results.NotFound();
        }

        if (invitation.AcceptedAt is not null)
        {
            return Results.Conflict(new { message = "This invitation was already accepted." });
        }

        db.Invitations.Remove(invitation);
        db.AddAudit(principal, "organization.invitation_revoked", "Invitation", invitation.Id, id, invitation.Email);
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetInvitationPreviewAsync(
        string token,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var invitation = await db.Invitations
            .Include(i => i.Organization)
            .FirstOrDefaultAsync(i => i.Token == token, cancellationToken);

        if (invitation is null)
        {
            return Results.NotFound();
        }

        return Results.Ok(new
        {
            OrganizationName = invitation.Organization?.Name ?? "Organization",
            Email = invitation.Email,
            Role = invitation.Role.ToString(),
            invitation.ExpiresAt,
            IsExpired = invitation.ExpiresAt <= DateTimeOffset.UtcNow,
            IsAccepted = invitation.AcceptedAt is not null,
        });
    }

    private static async Task<IResult> AcceptInvitationAsync(
        string token,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var invitation = await db.Invitations.FirstOrDefaultAsync(i => i.Token == token, cancellationToken);
        if (invitation is null)
        {
            return Results.NotFound();
        }

        if (invitation.AcceptedAt is not null)
        {
            return Results.Conflict(new { message = "This invitation was already accepted." });
        }

        if (invitation.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return Results.Conflict(new { message = "This invitation has expired." });
        }

        var user = await db.Users.FindAsync([principal.GetUserId()], cancellationToken);
        if (user is null || !string.Equals(user.Email, invitation.Email, StringComparison.OrdinalIgnoreCase))
        {
            return Results.Forbid();
        }

        var alreadyMember = await db.OrganizationMembers.AnyAsync(
            m => m.OrganizationId == invitation.OrganizationId && m.UserId == user.Id, cancellationToken);

        if (!alreadyMember)
        {
            db.OrganizationMembers.Add(new OrganizationMember
            {
                OrganizationId = invitation.OrganizationId,
                UserId = user.Id,
                Role = invitation.Role,
            });
        }

        invitation.AcceptedAt = DateTimeOffset.UtcNow;
        db.AddAudit(principal, "organization.invitation_accepted", "Invitation", invitation.Id, invitation.OrganizationId, user.Email);
        await db.SaveChangesAsync(cancellationToken);

        return Results.Ok(new { organizationId = invitation.OrganizationId });
    }

    // ---------- Organization services and overview ----------

    private static async Task<IResult> GetServicesAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.CanAccessOrganization(principal, id, cancellationToken))
        {
            return Results.Forbid();
        }

        var services = await db.Services
            .Where(s => s.OrganizationId == id)
            .OrderBy(s => s.Name)
            .Select(s => new
            {
                s.Id,
                s.Name,
                s.Description,
                s.GroupName,
                s.CurrentStatus,
                Monitors = s.Monitors.Where(m => !m.IsArchived).OrderBy(m => m.Name).Select(m => new
                {
                    m.Id,
                    m.Name,
                    m.Url,
                    m.Method,
                    m.IsEnabled,
                    m.Status,
                    m.LastCheckedAt,
                }).ToList(),
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(services);
    }

    private static async Task<IResult> GetOverviewAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.CanAccessOrganization(principal, id, cancellationToken))
        {
            return Results.Forbid();
        }

        var serviceIds = db.Services.Where(s => s.OrganizationId == id).Select(s => s.Id);
        return Results.Ok(new
        {
            services = await db.Services.CountAsync(s => s.OrganizationId == id, cancellationToken),
            monitors = await db.Monitors.CountAsync(m => serviceIds.Contains(m.ServiceId) && !m.IsArchived, cancellationToken),
            monitorsDown = await db.Monitors.CountAsync(m => serviceIds.Contains(m.ServiceId) && !m.IsArchived && m.Status == MonitorStatus.Down, cancellationToken),
            members = await db.OrganizationMembers.CountAsync(m => m.OrganizationId == id, cancellationToken),
        });
    }

    private static async Task<IResult> GetAuditAsync(
        Guid id,
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.IsOrganizationOwner(id, principal.GetUserId(), cancellationToken) && !principal.IsPlatformManager())
        {
            return Results.Forbid();
        }

        var entries = await db.AuditLogs
            .Where(a => a.OrganizationId == id)
            .OrderByDescending(a => a.CreatedAt)
            .Take(100)
            .Select(a => new
            {
                a.Id,
                a.Action,
                a.ResourceType,
                a.Description,
                a.CreatedAt,
                ActorEmail = db.Users.Where(u => u.Id == a.ActorUserId).Select(u => u.Email).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(entries);
    }

    private static string CreateToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }
}
