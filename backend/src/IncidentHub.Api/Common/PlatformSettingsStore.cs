using IncidentHub.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IncidentHub.Api.Common;

public static class PlatformSettingsStore
{
    public static readonly Guid SingletonId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public static async Task<PlatformSettings> GetAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var settings = await db.PlatformSettings.FindAsync([SingletonId], cancellationToken);
        if (settings is null)
        {
            settings = new PlatformSettings();
            db.PlatformSettings.Add(settings);
            await db.SaveChangesAsync(cancellationToken);
        }

        return settings;
    }
}
