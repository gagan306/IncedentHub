using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace IncidentHub.Api.Tests;

public class AuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Register_creates_account_and_returns_profile()
    {
        var email = $"new-{Guid.NewGuid():N}@example.com";
        var (_, me) = await TestData.RegisterAsync(factory, email);

        Assert.Equal(email, me.GetProperty("email").GetString());
        Assert.False(me.GetProperty("isPlatformManager").GetBoolean());
        Assert.Empty(me.GetProperty("organizations").EnumerateArray());
    }

    [Fact]
    public async Task Register_rejects_duplicate_email()
    {
        var email = $"dupe-{Guid.NewGuid():N}@example.com";
        await TestData.RegisterAsync(factory, email);

        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = TestData.Password,
            displayName = "Other User",
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_401()
    {
        var email = $"wrong-{Guid.NewGuid():N}@example.com";
        await TestData.AddUserAsync(factory, email);

        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "not-the-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_user_cannot_read_me()
    {
        var client = factory.CreateClient();
        var response = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logged_in_user_can_read_me()
    {
        var email = $"me-{Guid.NewGuid():N}@example.com";
        await TestData.AddUserAsync(factory, email);
        var client = await TestData.LoginAsync(factory, email);

        var response = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var me = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(email, me.GetProperty("email").GetString());
    }

    [Fact]
    public async Task Registration_validates_short_password()
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"short-{Guid.NewGuid():N}@example.com",
            password = "short",
            displayName = "Test User",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
