using System.Text.Json.Serialization;
using IncidentHub.Api;
using IncidentHub.Api.Common;
using IncidentHub.Api.Data;
using IncidentHub.Api.Features.Auth;
using IncidentHub.Api.Features.Incidents;
using IncidentHub.Api.Features.Monitoring;
using IncidentHub.Api.Features.Notifications;
using IncidentHub.Api.Features.Organizations;
using IncidentHub.Api.Features.Platform;
using IncidentHub.Api.Features.Realtime;
using IncidentHub.Api.Features.StatusPages;
using IncidentHub.Api.Monitoring;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

var connectionString = builder.Configuration.GetConnectionString("Default");
var hasDatabase = !string.IsNullOrWhiteSpace(connectionString);

if (!hasDatabase && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "ConnectionStrings:Default is required outside Development. "
        + "Set the ConnectionStrings__Default environment variable.");
}

// One shared PostgreSQL pool for the whole application.
if (hasDatabase)
{
    builder.Services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).Build());
}

// In Development without a database, an in-memory store keeps the app usable.
// It is never used in other environments (see the check above).
builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (hasDatabase)
    {
        options.UseNpgsql(connectionString);
    }
    else
    {
        options.UseInMemoryDatabase("incidenthub-development");
    }
});

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "incidenthub_auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
        // API clients get status codes, not HTML redirects.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthExtensions.PlatformManagerPolicy, policy =>
        policy.RequireClaim(AuthExtensions.PlatformManagerClaim, "true"));
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

// Cookies must be allowed from the dev frontend origin.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173"];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials());
});

// The monitoring worker shares one SSRF-protected HTTP client.
builder.Services.AddSingleton(_ =>
{
    var httpClient = new HttpClient(SsrfProtectedHandler.Create())
    {
        Timeout = Timeout.InfiniteTimeSpan, // each check sets its own timeout
    };
    return new MonitorChecker(httpClient);
});
builder.Services.AddHostedService<MonitorWorker>();

// Real-time updates and background email delivery.
builder.Services.AddSignalR();
builder.Services.AddSingleton<RealtimeNotifier>();
builder.Services.AddSingleton<EmailQueue>();
builder.Services.AddSingleton<IEmailSender, LogEmailSender>();
builder.Services.AddScoped<IncidentNotificationService>();
builder.Services.AddHostedService<EmailDispatchService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Apply migrations and create the first platform manager if configured.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (db.Database.IsRelational())
    {
        await MigrateWithRetryAsync(db, app.Logger);
        await Bootstrap.SeedPlatformManagerAsync(db, app.Configuration, app.Logger);
    }
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", async (IServiceProvider services, CancellationToken cancellationToken) =>
{
    var database = "not configured";
    var dataSource = services.GetService<NpgsqlDataSource>();
    if (dataSource is not null)
    {
        try
        {
            await using var command = dataSource.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(cancellationToken);
            database = "ok";
        }
        catch (Exception)
        {
            database = "unavailable";
        }
    }
    else if (!hasDatabase)
    {
        database = "in-memory (development)";
    }

    return Results.Ok(new
    {
        status = "ok",
        service = "IncidentHub.Api",
        database,
        timeUtc = DateTime.UtcNow,
    });
})
.WithName("GetHealth");

app.MapAuthEndpoints();
app.MapPlatformEndpoints();
app.MapOrganizationEndpoints();
app.MapMonitorEndpoints();
app.MapIncidentEndpoints();
app.MapStatusPageEndpoints();
app.MapHub<RealtimeHub>("/hubs/realtime");

app.Run();

static async Task MigrateWithRetryAsync(AppDbContext db, ILogger logger)
{
    for (var attempt = 1; attempt <= 10; attempt++)
    {
        try
        {
            await db.Database.MigrateAsync();
            return;
        }
        catch (Exception error) when (attempt < 10)
        {
            logger.LogWarning("Database migration attempt {Attempt} failed: {Message}", attempt, error.Message);
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }
}

// Needed so integration tests can start the app with WebApplicationFactory<Program>.
public partial class Program;
