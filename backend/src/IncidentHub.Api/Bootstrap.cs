using IncidentHub.Api.Common;
using IncidentHub.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IncidentHub.Api;

/// <summary>
/// Creates the first platform manager from configuration on startup.
/// Set Bootstrap__PlatformManagerEmail and Bootstrap__PlatformManagerPassword.
/// Nothing is created when either value is empty.
/// </summary>
public static class Bootstrap
{
    public static async Task SeedPlatformManagerAsync(
        AppDbContext db,
        IConfiguration configuration,
        ILogger logger)
    {
        var email = configuration["Bootstrap:PlatformManagerEmail"]?.Trim().ToLowerInvariant();
        var password = configuration["Bootstrap:PlatformManagerPassword"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        if (await db.Users.AnyAsync(u => u.Email == email))
        {
            return;
        }

        db.Users.Add(new User
        {
            Email = email,
            DisplayName = "Platform Manager",
            PasswordHash = Passwords.Hash(password),
            IsPlatformManager = true,
        });

        await db.SaveChangesAsync();
        logger.LogInformation("Created the bootstrap platform manager account {Email}.", email);
    }
}
