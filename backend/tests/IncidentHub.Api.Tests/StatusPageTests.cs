using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IncidentHub.Api.Data;
using Microsoft.Extensions.DependencyInjection;
using Monitor = IncidentHub.Api.Data.Monitor;

namespace IncidentHub.Api.Tests;

public class StatusPageTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private sealed record Seeded(Guid OrgId, Guid ServiceId, string OwnerEmail, string MemberEmail, string Slug);

    private async Task<Seeded> SeedAsync(bool published = true)
    {
        var suffix = Guid.NewGuid().ToString("N");
        var ownerEmail = $"owner-{suffix}@example.com";
        var memberEmail = $"member-{suffix}@example.com";
        var slug = $"status-{suffix}";

        var owner = await TestData.AddUserAsync(factory, ownerEmail);
        var member = await TestData.AddUserAsync(factory, memberEmail);
        var organization = await TestData.AddOrganizationAsync(
            factory, $"Public Org {suffix}",
            (owner.Id, OrganizationRole.Owner), (member.Id, OrganizationRole.Member));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = new Service
        {
            OrganizationId = organization.Id,
            Name = $"Website {suffix}",
            GroupName = "Website",
            CurrentStatus = ServiceStatus.Operational,
        };
        db.Services.Add(service);
        var monitor = new Monitor
        {
            ServiceId = service.Id,
            Name = "Homepage",
            Url = "https://internal.example.com/private-health",
            FailureThreshold = 3,
            RecoveryThreshold = 2,
            Status = MonitorStatus.Up,
        };
        db.Monitors.Add(monitor);
        for (var i = 0; i < 4; i++)
        {
            db.MonitorChecks.Add(new MonitorCheck
            {
                MonitorId = monitor.Id,
                CheckedAt = DateTimeOffset.UtcNow.AddMinutes(-10 * i),
                IsReachable = i != 3,
                HttpStatusCode = i != 3 ? 200 : 500,
                ResponseTimeMs = 100 + i,
            });
        }
        await db.SaveChangesAsync();

        var ownerClient = await TestData.LoginAsync(factory, ownerEmail);
        var save = await ownerClient.PutAsJsonAsync($"/api/organizations/{organization.Id}/status-page", new
        {
            name = "Public Status",
            slug,
            isPublished = published,
            serviceIds = new[] { service.Id },
        });
        save.EnsureSuccessStatusCode();

        return new Seeded(organization.Id, service.Id, ownerEmail, memberEmail, slug);
    }

    [Fact]
    public async Task Published_page_is_public_and_shows_uptime_without_private_data()
    {
        var seeded = await SeedAsync();
        var anonymous = factory.CreateClient();

        var response = await anonymous.GetAsync($"/api/public/status/{seeded.Slug}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("Public Org", json);
        Assert.Contains("Website", json);
        Assert.Contains("\"uptime\"", json);
        // Private monitor URL, member emails and internal data must not leak.
        Assert.DoesNotContain("internal.example.com", json);
        Assert.DoesNotContain(seeded.OwnerEmail, json);
        Assert.DoesNotContain(seeded.MemberEmail, json);
    }

    [Fact]
    public async Task Unpublished_page_returns_404()
    {
        var seeded = await SeedAsync(published: false);
        var anonymous = factory.CreateClient();

        var response = await anonymous.GetAsync($"/api/public/status/{seeded.Slug}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Member_and_foreign_owner_cannot_change_the_page()
    {
        var seeded = await SeedAsync();
        var memberClient = await TestData.LoginAsync(factory, seeded.MemberEmail);

        var memberSave = await memberClient.PutAsJsonAsync($"/api/organizations/{seeded.OrgId}/status-page", new
        {
            name = "Hacked",
            slug = "hacked",
            isPublished = true,
            serviceIds = Array.Empty<Guid>(),
        });
        Assert.Equal(HttpStatusCode.Forbidden, memberSave.StatusCode);

        var foreignOwnerEmail = $"foreign-{Guid.NewGuid():N}@example.com";
        var foreignOwner = await TestData.AddUserAsync(factory, foreignOwnerEmail);
        await TestData.AddOrganizationAsync(factory, $"Foreign {Guid.NewGuid():N}", (foreignOwner.Id, OrganizationRole.Owner));
        var foreignClient = await TestData.LoginAsync(factory, foreignOwnerEmail);

        var foreignSave = await foreignClient.PutAsJsonAsync($"/api/organizations/{seeded.OrgId}/status-page", new
        {
            name = "Hacked",
            slug = "hacked",
            isPublished = true,
            serviceIds = Array.Empty<Guid>(),
        });
        Assert.Equal(HttpStatusCode.Forbidden, foreignSave.StatusCode);
    }

    [Fact]
    public async Task Public_incident_history_hides_internal_notes_and_active_incidents()
    {
        var seeded = await SeedAsync();
        var owner = await TestData.LoginAsync(factory, seeded.OwnerEmail);

        var createResolved = await owner.PostAsJsonAsync("/api/incidents", new
        {
            organizationId = seeded.OrgId,
            title = "Resolved outage",
            description = "Internal description with secrets.",
            severity = "Major",
            serviceIds = new[] { seeded.ServiceId },
        });
        var resolvedId = (await createResolved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        await owner.PostAsJsonAsync($"/api/incidents/{resolvedId}/updates", new { message = "internal secret note", visibility = "Internal" });
        await owner.PostAsJsonAsync($"/api/incidents/{resolvedId}/updates", new { message = "public resolved update", visibility = "Public" });
        await owner.PatchAsJsonAsync($"/api/incidents/{resolvedId}/status", new { status = "Resolved" });

        var createActive = await owner.PostAsJsonAsync("/api/incidents", new
        {
            organizationId = seeded.OrgId,
            title = "Still active",
            description = "Active incident.",
            severity = "Minor",
            serviceIds = new[] { seeded.ServiceId },
        });
        var activeId = (await createActive.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var anonymous = factory.CreateClient();
        var historyJson = await anonymous.GetStringAsync($"/api/public/status/{seeded.Slug}/incidents");

        Assert.Contains("Resolved outage", historyJson);
        Assert.Contains("public resolved update", historyJson);
        Assert.DoesNotContain("internal secret note", historyJson);
        Assert.DoesNotContain("Internal description with secrets", historyJson);
        Assert.DoesNotContain("Still active", historyJson);

        var pageJson = await anonymous.GetStringAsync($"/api/public/status/{seeded.Slug}");
        Assert.Contains("Still active", pageJson);
        Assert.DoesNotContain($"\"id\":\"{activeId}\"", historyJson);
    }
}
