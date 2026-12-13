using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace IncidentHub.Api.Data;

/// <summary>
/// Used only by the EF Core command line tools when creating migrations.
/// The real application uses the configured connection string.
/// </summary>
public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=incidenthub;Username=incidenthub;Password=incidenthub")
            .Options;

        return new AppDbContext(options);
    }
}
