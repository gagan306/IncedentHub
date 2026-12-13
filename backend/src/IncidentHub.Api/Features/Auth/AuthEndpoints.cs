using System.Security.Claims;
using IncidentHub.Api.Common;
using IncidentHub.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace IncidentHub.Api.Features.Auth;

public static class AuthEndpoints
{
    public record RegisterRequest(string Email, string Password, string DisplayName);
    public record LoginRequest(string Email, string Password);
    public record MembershipDto(Guid OrganizationId, string OrganizationName, string Slug, string Role);
    public record MeResponse(
        Guid Id,
        string Email,
        string DisplayName,
        bool IsPlatformManager,
        List<MembershipDto> Organizations);

    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/register", RegisterAsync);
        group.MapPost("/login", LoginAsync);
        group.MapPost("/logout", LogoutAsync).RequireAuthorization();
        group.MapGet("/me", MeAsync).RequireAuthorization();

        return group;
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        AppDbContext db,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var email = (request.Email ?? "").Trim().ToLowerInvariant();
        var displayName = (request.DisplayName ?? "").Trim();

        if (!IsValidEmail(email))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["Enter a valid email address."] });
        }

        if (displayName.Length is < 2 or > 100)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["displayName"] = ["Name must be 2 to 100 characters."] });
        }

        if ((request.Password ?? "").Length < 10)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = ["Password must be at least 10 characters."] });
        }

        if (await db.Users.AnyAsync(u => u.Email == email, cancellationToken))
        {
            return Results.Conflict(new { message = "An account with this email already exists." });
        }

        var user = new User
        {
            Email = email,
            DisplayName = displayName,
            PasswordHash = Passwords.Hash(request.Password),
        };

        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        await SignInAsync(http, user);

        return Results.Created("/api/auth/me", await BuildMeAsync(db, user, cancellationToken));
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        AppDbContext db,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var email = (request.Email ?? "").Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

        if (user is null || !Passwords.Verify(request.Password ?? "", user.PasswordHash))
        {
            return Results.Unauthorized();
        }

        if (!user.IsActive)
        {
            return Results.Forbid();
        }

        await SignInAsync(http, user);
        return Results.Ok(await BuildMeAsync(db, user, cancellationToken));
    }

    private static async Task<IResult> LogoutAsync(HttpContext http)
    {
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.NoContent();
    }

    private static async Task<IResult> MeAsync(
        ClaimsPrincipal principal,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.FindAsync([principal.GetUserId()], cancellationToken);
        return user is null ? Results.Unauthorized() : Results.Ok(await BuildMeAsync(db, user, cancellationToken));
    }

    public static async Task<MeResponse> BuildMeAsync(AppDbContext db, User user, CancellationToken cancellationToken)
    {
        var memberships = await db.OrganizationMembers
            .Where(m => m.UserId == user.Id)
            .Join(db.Organizations, m => m.OrganizationId, o => o.Id,
                (m, o) => new MembershipDto(o.Id, o.Name, o.Slug, m.Role.ToString()))
            .ToListAsync(cancellationToken);

        return new MeResponse(user.Id, user.Email, user.DisplayName, user.IsPlatformManager, memberships);
    }

    private static async Task SignInAsync(HttpContext http, User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.DisplayName),
        };

        if (user.IsPlatformManager)
        {
            claims.Add(new Claim(AuthExtensions.PlatformManagerClaim, "true"));
        }

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddDays(7),
            });
    }

    private static bool IsValidEmail(string email)
    {
        return email.Length is > 3 and <= 320
            && email.Contains('@')
            && System.Net.Mail.MailAddress.TryCreate(email, out _);
    }
}
