using IncidentHub.Api.Data;
using IncidentHub.Api.Features.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;

namespace IncidentHub.Api.Tests;

public class NotificationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Same_event_is_not_queued_twice_for_a_recipient()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var owner = await TestData.AddUserAsync(factory, $"owner-{suffix}@example.com");
        var member = await TestData.AddUserAsync(factory, $"member-{suffix}@example.com");
        var organization = await TestData.AddOrganizationAsync(
            factory, $"Notify {suffix}",
            (owner.Id, OrganizationRole.Owner), (member.Id, OrganizationRole.Member));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var notifier = scope.ServiceProvider.GetRequiredService<IncidentNotificationService>();

        var incident = new Incident
        {
            OrganizationId = organization.Id,
            Title = "Dedupe test",
            Description = "Testing duplicate protection.",
            Severity = IncidentSeverity.Major,
        };
        db.Incidents.Add(incident);
        await db.SaveChangesAsync();

        await notifier.NotifyAsync(db, incident, "status-Investigating", "Status changed.", true, CancellationToken.None);
        await notifier.NotifyAsync(db, incident, "status-Investigating", "Status changed.", true, CancellationToken.None);

        var queued = await db.EmailNotifications.CountAsync(n => n.IncidentId == incident.Id);
        Assert.Equal(2, queued); // one per member, not four
    }

    [Fact]
    public async Task Internal_updates_do_not_queue_email_but_public_updates_do()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var ownerEmail = $"owner-{suffix}@example.com";
        var owner = await TestData.AddUserAsync(factory, ownerEmail);
        var organization = await TestData.AddOrganizationAsync(factory, $"Notify2 {suffix}", (owner.Id, OrganizationRole.Owner));
        var client = await TestData.LoginAsync(factory, ownerEmail);

        var create = await client.PostAsJsonAsync("/api/incidents", new
        {
            organizationId = organization.Id,
            title = "Email behavior",
            description = "Testing email rules.",
            severity = "Minor",
        });
        var incidentId = (await create.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetGuid();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var afterCreate = await db.EmailNotifications.CountAsync(n => n.IncidentId == incidentId);
        Assert.Equal(1, afterCreate); // the single owner

        await client.PostAsJsonAsync($"/api/incidents/{incidentId}/updates", new { message = "secret internal note", visibility = "Internal" });
        Assert.Equal(afterCreate, await db.EmailNotifications.CountAsync(n => n.IncidentId == incidentId));

        await client.PostAsJsonAsync($"/api/incidents/{incidentId}/updates", new { message = "public update", visibility = "Public" });
        Assert.True(await db.EmailNotifications.CountAsync(n => n.IncidentId == incidentId) > afterCreate);
    }
}
