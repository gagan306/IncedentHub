using System.Security.Claims;
using IncidentHub.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IncidentHub.Api.Common;

public static class AuthExtensions
{
    public const string PlatformManagerClaim = "platform_manager";
    public const string PlatformManagerPolicy = "PlatformManager";

    public static Guid GetUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : Guid.Empty;
    }

    public static bool IsPlatformManager(this ClaimsPrincipal principal)
    {
        return principal.HasClaim(PlatformManagerClaim, "true");
    }

    public static async Task<OrganizationMember?> FindMembership(
        this AppDbContext db,
        Guid organizationId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        return await db.OrganizationMembers.FirstOrDefaultAsync(
            m => m.OrganizationId == organizationId && m.UserId == userId,
            cancellationToken);
    }

    public static async Task<bool> CanAccessOrganization(
        this AppDbContext db,
        ClaimsPrincipal principal,
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        if (principal.IsPlatformManager())
        {
            return true;
        }

        return await db.FindMembership(organizationId, principal.GetUserId(), cancellationToken) is not null;
    }

    public static async Task<bool> IsOrganizationOwner(
        this AppDbContext db,
        Guid organizationId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var membership = await db.FindMembership(organizationId, userId, cancellationToken);
        return membership?.Role == OrganizationRole.Owner;
    }

    /// <summary>Records an important action for the audit history.</summary>
    public static void AddAudit(
        this AppDbContext db,
        ClaimsPrincipal? actor,
        string action,
        string resourceType,
        Guid? resourceId,
        Guid? organizationId = null,
        string? description = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = actor?.GetUserId(),
            OrganizationId = organizationId,
            Action = action,
            ResourceType = resourceType,
            ResourceId = resourceId,
            Description = description,
        });
    }
}
