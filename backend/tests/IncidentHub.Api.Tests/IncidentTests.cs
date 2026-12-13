using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IncidentHub.Api.Data;
using Microsoft.Extensions.DependencyInjection;

namespace IncidentHub.Api.Tests;

public class IncidentTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(Guid OrgId, Guid ServiceId, string OwnerEmail, string MemberEmail)> SeedAsync()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var ownerEmail = $"owner-{suffix}@example.com";
        var memberEmail = $"member-{suffix}@example.com";
        var owner = await TestData.AddUserAsync(factory, ownerEmail);
        var member = await TestData.AddUserAsync(factory, memberEmail);
        var organization = await TestData.AddOrganizationAsync(
            factory, $"Org {suffix}",
            (owner.Id, OrganizationRole.Owner), (member.Id, OrganizationRole.Member));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = new Service { OrganizationId = organization.Id, Name = $"API {suffix}", GroupName = "API" };
        db.Services.Add(service);
        await db.SaveChangesAsync();

        return (organization.Id, service.Id, ownerEmail, memberEmail);
    }

    private static async Task<Guid> CreateIncidentAsync(
        HttpClient client, Guid orgId, Guid serviceId, string title = "Checkout is failing")
    {
        var response = await client.PostAsJsonAsync("/api/incidents", new
        {
            organizationId = orgId,
            title,
            description = "Customers cannot complete payments.",
            severity = "Major",
            serviceIds = new[] { serviceId },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Member_creates_incident_and_reads_it()
    {
        var (orgId, serviceId, _, memberEmail) = await SeedAsync();
        var client = await TestData.LoginAsync(factory, memberEmail);

        var id = await CreateIncidentAsync(client, orgId, serviceId);
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/incidents/{id}");

        Assert.Equal("Checkout is failing", detail.GetProperty("title").GetString());
        Assert.Equal("Major", detail.GetProperty("severity").GetString());
        Assert.Equal("Reported", detail.GetProperty("status").GetString());
        Assert.Single(detail.GetProperty("services").EnumerateArray());
    }

    [Fact]
    public async Task Outsider_cannot_read_or_post_updates()
    {
        var (orgId, serviceId, ownerEmail, _) = await SeedAsync();
        var owner = await TestData.LoginAsync(factory, ownerEmail);
        var id = await CreateIncidentAsync(owner, orgId, serviceId);

        var outsiderEmail = $"outsider-{Guid.NewGuid():N}@example.com";
        await TestData.AddUserAsync(factory, outsiderEmail);
        var outsider = await TestData.LoginAsync(factory, outsiderEmail);

        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.GetAsync($"/api/incidents/{id}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await outsider.PostAsJsonAsync($"/api/incidents/{id}/updates", new { message = "hi", visibility = "Public" })).StatusCode);
    }

    [Fact]
    public async Task Internal_and_public_updates_are_stored_separately()
    {
        var (orgId, serviceId, ownerEmail, _) = await SeedAsync();
        var client = await TestData.LoginAsync(factory, ownerEmail);
        var id = await CreateIncidentAsync(client, orgId, serviceId);

        await client.PostAsJsonAsync($"/api/incidents/{id}/updates", new { message = "Private note", visibility = "Internal" });
        await client.PostAsJsonAsync($"/api/incidents/{id}/updates", new { message = "Public note", visibility = "Public" });

        var updates = await client.GetFromJsonAsync<JsonElement>($"/api/incidents/{id}/updates");
        var list = updates.EnumerateArray().ToList();

        Assert.Contains(list, u => u.GetProperty("message").GetString() == "Private note" && u.GetProperty("visibility").GetString() == "Internal");
        Assert.Contains(list, u => u.GetProperty("message").GetString() == "Public note" && u.GetProperty("visibility").GetString() == "Public");
    }

    [Fact]
    public async Task Status_change_is_recorded_in_timeline_and_sets_resolved_at()
    {
        var (orgId, serviceId, ownerEmail, _) = await SeedAsync();
        var client = await TestData.LoginAsync(factory, ownerEmail);
        var id = await CreateIncidentAsync(client, orgId, serviceId);

        var change = await client.PatchAsJsonAsync($"/api/incidents/{id}/status", new { status = "Resolved" });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);

        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/incidents/{id}");
        Assert.Equal("Resolved", detail.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, detail.GetProperty("resolvedAt").ValueKind);

        var timeline = await client.GetFromJsonAsync<JsonElement>($"/api/incidents/{id}/timeline");
        Assert.Contains(timeline.EnumerateArray(), entry => entry.GetProperty("eventType").GetString() == "incident.status_changed");
    }

    [Fact]
    public async Task Commander_must_be_an_organization_member()
    {
        var (orgId, serviceId, ownerEmail, _) = await SeedAsync();
        var client = await TestData.LoginAsync(factory, ownerEmail);
        var id = await CreateIncidentAsync(client, orgId, serviceId);

        var outsiderEmail = $"commander-{Guid.NewGuid():N}@example.com";
        var outsider = await TestData.AddUserAsync(factory, outsiderEmail);

        var response = await client.PatchAsJsonAsync($"/api/incidents/{id}/commander", new { userId = outsider.Id });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Service_from_another_organization_is_rejected()
    {
        var (orgId, _, ownerEmail, _) = await SeedAsync();
        var (_, otherServiceId, _, _) = await SeedAsync();
        var client = await TestData.LoginAsync(factory, ownerEmail);

        var response = await client.PostAsJsonAsync("/api/incidents", new
        {
            organizationId = orgId,
            title = "Cross org",
            description = "Trying to attach a foreign service.",
            severity = "Minor",
            serviceIds = new[] { otherServiceId },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Member_list_only_contains_own_organization_incidents()
    {
        var (orgId, serviceId, ownerEmail, _) = await SeedAsync();
        var (otherOrgId, otherServiceId, otherOwnerEmail, _) = await SeedAsync();

        var client = await TestData.LoginAsync(factory, ownerEmail);
        await CreateIncidentAsync(client, orgId, serviceId, "Mine");

        var otherClient = await TestData.LoginAsync(factory, otherOwnerEmail);
        await CreateIncidentAsync(otherClient, otherOrgId, otherServiceId, "Theirs");

        var mine = await client.GetFromJsonAsync<JsonElement>($"/api/incidents?organizationId={orgId}");
        Assert.All(mine.GetProperty("items").EnumerateArray(), item =>
            Assert.Equal("Mine", item.GetProperty("title").GetString()));

        var forbidden = await client.GetAsync($"/api/incidents?organizationId={otherOrgId}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }
}
