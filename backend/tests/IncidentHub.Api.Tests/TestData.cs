using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IncidentHub.Api.Common;
using IncidentHub.Api.Data;
using Microsoft.Extensions.DependencyInjection;

namespace IncidentHub.Api.Tests;

public static class TestData
{
    public const string Password = "correct-horse-battery";

    public static async Task<User> AddUserAsync(
        ApiFactory factory, string email, bool platformManager = false, string password = Password)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User
        {
            Email = email,
            DisplayName = email.Split('@')[0],
            PasswordHash = Passwords.Hash(password),
            IsPlatformManager = platformManager,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public static async Task<Organization> AddOrganizationAsync(
        ApiFactory factory, string name, params (Guid UserId, OrganizationRole Role)[] members)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var organization = new Organization { Name = name, Slug = name.ToLowerInvariant().Replace(' ', '-') };
        db.Organizations.Add(organization);

        foreach (var (userId, role) in members)
        {
            db.OrganizationMembers.Add(new OrganizationMember
            {
                OrganizationId = organization.Id,
                UserId = userId,
                Role = role,
            });
        }

        await db.SaveChangesAsync();
        return organization;
    }

    public static async Task<HttpClient> LoginAsync(ApiFactory factory, string email, string password = Password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        return client;
    }

    public static async Task<(HttpClient Client, JsonElement Me)> RegisterAsync(
        ApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = Password,
            displayName = "Test User",
        });
        response.EnsureSuccessStatusCode();
        var me = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (client, me);
    }

    public static HttpStatusCode StatusOf(this HttpResponseMessage response) => response.StatusCode;
}
