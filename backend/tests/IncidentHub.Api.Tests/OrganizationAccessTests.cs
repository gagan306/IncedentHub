using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IncidentHub.Api.Data;

namespace IncidentHub.Api.Tests;

public class OrganizationAccessTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Member_of_another_organization_gets_403()
    {
        var ownerEmail = $"owner-{Guid.NewGuid():N}@example.com";
        var outsiderEmail = $"outsider-{Guid.NewGuid():N}@example.com";
        var owner = await TestData.AddUserAsync(factory, ownerEmail);
        await TestData.AddUserAsync(factory, outsiderEmail);
        var organization = await TestData.AddOrganizationAsync(factory, "Acme", (owner.Id, OrganizationRole.Owner));

        var outsider = await TestData.LoginAsync(factory, outsiderEmail);
        var response = await outsider.GetAsync($"/api/organizations/{organization.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Member_can_read_organization_but_cannot_invite()
    {
        var ownerEmail = $"owner2-{Guid.NewGuid():N}@example.com";
        var memberEmail = $"member2-{Guid.NewGuid():N}@example.com";
        var owner = await TestData.AddUserAsync(factory, ownerEmail);
        var member = await TestData.AddUserAsync(factory, memberEmail);
        var organization = await TestData.AddOrganizationAsync(
            factory, "Beta", (owner.Id, OrganizationRole.Owner), (member.Id, OrganizationRole.Member));

        var memberClient = await TestData.LoginAsync(factory, memberEmail);

        var read = await memberClient.GetAsync($"/api/organizations/{organization.Id}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var invite = await memberClient.PostAsJsonAsync(
            $"/api/organizations/{organization.Id}/invitations",
            new { email = "new@example.com", role = "Member" });
        Assert.Equal(HttpStatusCode.Forbidden, invite.StatusCode);
    }

    [Fact]
    public async Task Owner_can_invite_and_user_can_accept()
    {
        var ownerEmail = $"owner3-{Guid.NewGuid():N}@example.com";
        var invitedEmail = $"invited3-{Guid.NewGuid():N}@example.com";
        var owner = await TestData.AddUserAsync(factory, ownerEmail);
        var invited = await TestData.AddUserAsync(factory, invitedEmail);
        var organization = await TestData.AddOrganizationAsync(factory, "Gamma", (owner.Id, OrganizationRole.Owner));

        var ownerClient = await TestData.LoginAsync(factory, ownerEmail);
        var inviteResponse = await ownerClient.PostAsJsonAsync(
            $"/api/organizations/{organization.Id}/invitations",
            new { email = invitedEmail, role = "Member" });
        Assert.Equal(HttpStatusCode.Created, inviteResponse.StatusCode);

        var invite = await inviteResponse.Content.ReadFromJsonAsync<JsonElement>();
        var token = invite.GetProperty("token").GetString();

        var invitedClient = await TestData.LoginAsync(factory, invitedEmail);
        var accept = await invitedClient.PostAsync($"/api/invitations/{token}/accept", null);
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);

        var memberships = await invitedClient.GetFromJsonAsync<JsonElement>("/api/organizations");
        Assert.Contains(memberships.EnumerateArray(), m => m.GetProperty("id").GetGuid() == organization.Id);
    }

    [Fact]
    public async Task Invitation_cannot_be_accepted_by_a_different_user()
    {
        var ownerEmail = $"owner4-{Guid.NewGuid():N}@example.com";
        var invitedEmail = $"invited4-{Guid.NewGuid():N}@example.com";
        var otherEmail = $"other4-{Guid.NewGuid():N}@example.com";
        var owner = await TestData.AddUserAsync(factory, ownerEmail);
        await TestData.AddUserAsync(factory, invitedEmail);
        await TestData.AddUserAsync(factory, otherEmail);
        var organization = await TestData.AddOrganizationAsync(factory, "Delta", (owner.Id, OrganizationRole.Owner));

        var ownerClient = await TestData.LoginAsync(factory, ownerEmail);
        var inviteResponse = await ownerClient.PostAsJsonAsync(
            $"/api/organizations/{organization.Id}/invitations",
            new { email = invitedEmail, role = "Member" });
        var invite = await inviteResponse.Content.ReadFromJsonAsync<JsonElement>();
        var token = invite.GetProperty("token").GetString();

        var otherClient = await TestData.LoginAsync(factory, otherEmail);
        var accept = await otherClient.PostAsync($"/api/invitations/{token}/accept", null);

        Assert.Equal(HttpStatusCode.Forbidden, accept.StatusCode);
    }

    [Fact]
    public async Task Member_can_leave_but_owner_cannot_be_removed()
    {
        var ownerEmail = $"owner5-{Guid.NewGuid():N}@example.com";
        var memberEmail = $"member5-{Guid.NewGuid():N}@example.com";
        var owner = await TestData.AddUserAsync(factory, ownerEmail);
        var member = await TestData.AddUserAsync(factory, memberEmail);
        var organization = await TestData.AddOrganizationAsync(
            factory, "Epsilon", (owner.Id, OrganizationRole.Owner), (member.Id, OrganizationRole.Member));

        var memberClient = await TestData.LoginAsync(factory, memberEmail);
        var leave = await memberClient.DeleteAsync($"/api/organizations/{organization.Id}/members/{member.Id}");
        Assert.Equal(HttpStatusCode.NoContent, leave.StatusCode);

        var ownerClient = await TestData.LoginAsync(factory, ownerEmail);
        var removeOwner = await ownerClient.DeleteAsync($"/api/organizations/{organization.Id}/members/{owner.Id}");
        Assert.Equal(HttpStatusCode.Conflict, removeOwner.StatusCode);
    }

    [Fact]
    public async Task Platform_manager_can_read_any_organization()
    {
        var ownerEmail = $"owner6-{Guid.NewGuid():N}@example.com";
        var adminEmail = $"admin6-{Guid.NewGuid():N}@example.com";
        var owner = await TestData.AddUserAsync(factory, ownerEmail);
        await TestData.AddUserAsync(factory, adminEmail, platformManager: true);
        var organization = await TestData.AddOrganizationAsync(factory, "Zeta", (owner.Id, OrganizationRole.Owner));

        var admin = await TestData.LoginAsync(factory, adminEmail);
        var response = await admin.GetAsync($"/api/organizations/{organization.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Non_platform_manager_cannot_use_platform_routes()
    {
        var email = $"plain-{Guid.NewGuid():N}@example.com";
        await TestData.AddUserAsync(factory, email);

        var client = await TestData.LoginAsync(factory, email);
        var response = await client.GetAsync("/api/platform/organizations");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
