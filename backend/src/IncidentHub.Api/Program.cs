using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// OpenAPI document generation (served at /openapi/v1.json in development).
builder.Services.AddOpenApi();

// A single shared PostgreSQL connection pool for the whole application.
// The connection string comes from configuration or the
// ConnectionStrings__Default environment variable. It is intentionally
// optional so the API can still start (and report "not configured") when
// no database is available, for example in unit tests.
var connectionString = builder.Configuration.GetConnectionString("Default");
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).Build());
}

// The React app runs on http://localhost:5173 during local development.
// In the Docker setup the web server proxies /api to this API, so the
// browser sees one origin and CORS is not needed in production.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173"];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors();

// Simple health endpoint used by Docker, CI and the frontend.
// It reports the API itself and whether the database answers a quick query.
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
            // Do not leak connection details to the caller.
            database = "unavailable";
        }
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

app.Run();

// Needed so integration tests can start the app with WebApplicationFactory<Program>.
public partial class Program;
