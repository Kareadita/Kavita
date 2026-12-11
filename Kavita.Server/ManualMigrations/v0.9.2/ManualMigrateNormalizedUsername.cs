using System.Linq;
using System.Threading.Tasks;
using Kavita.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.ManualMigrations.v0._9._2;

/// <summary>
/// NormalizedUsername was getting stale, update all users
/// </summary>
public class ManualMigrateNormalizedUsername : ManualMigration
{
    protected override string MigrationName => nameof(ManualMigrateNormalizedUsername);
    protected override async Task ExecuteAsync(DataContext context, ILogger logger)
    {
        var updated = await context.AppUser
            .Where(u => u.UserName != null && u.NormalizedUserName != u.UserName.ToUpper())
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.NormalizedUserName, u => u.UserName!.ToUpper()));

        logger.LogInformation("Fixed the normalized username on {Count} users", updated);
    }
}
