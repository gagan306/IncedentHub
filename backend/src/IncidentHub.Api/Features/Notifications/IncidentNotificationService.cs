using IncidentHub.Api.Data;
using IncidentHub.Api.Features.Realtime;
using Microsoft.EntityFrameworkCore;

namespace IncidentHub.Api.Features.Notifications;

/// <summary>
/// One place that handles "something changed on an incident": push a live
/// event and queue email for organization members. Duplicate emails for the
/// same event and recipient are prevented by a unique deduplication key.
/// </summary>
public sealed class IncidentNotificationService(
    RealtimeNotifier realtime,
    EmailQueue emailQueue,
    ILogger<IncidentNotificationService> logger)
{
    public async Task NotifyAsync(
        AppDbContext db,
        Incident incident,
        string eventKey,
        string summary,
        bool emailMembers,
        CancellationToken cancellationToken)
    {
        await realtime.IncidentChangedAsync(incident.OrganizationId, incident.Id, eventKey);

        if (!emailMembers)
        {
            return;
        }

        var recipients = await db.OrganizationMembers
            .Where(m => m.OrganizationId == incident.OrganizationId)
            .Join(db.Users, m => m.UserId, u => u.Id, (_, user) => user)
            .Where(user => user.IsActive)
            .Select(user => user.Email)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var recipient in recipients)
        {
            var dedupKey = $"incident:{incident.Id}:{eventKey}:{recipient}".ToLowerInvariant();
            if (await db.EmailNotifications.AnyAsync(n => n.DedupKey == dedupKey, cancellationToken))
            {
                continue;
            }

            db.EmailNotifications.Add(new EmailNotification
            {
                OrganizationId = incident.OrganizationId,
                IncidentId = incident.Id,
                RecipientEmail = recipient,
                Subject = $"[IncidentHub] {incident.Severity}: {incident.Title}",
                Body = $"{summary}\n\nIncident: {incident.Title}\nStatus: {incident.Status}\n\n"
                    + "Open IncidentHub to see the full timeline.",
                DedupKey = dedupKey,
            });
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A concurrent request already queued the same notification.
            logger.LogDebug("Duplicate notification skipped for incident {IncidentId}.", incident.Id);
        }

        emailQueue.Signal();
    }
}
