using System.Linq;
using System.Threading.Tasks;
using Kavita.Database;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Scrobble;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.ManualMigrations.v0._9._2;

/// <summary>
/// Clears <see cref="ScrobbleError"/> as they'll default to <see cref="ScrobbleProvider.Kavita"/> which will be ignored
/// by the code
/// </summary>
public class ManualMigrationClearScrobbleErrors: ManualMigration
{
    protected override string MigrationName => nameof(ManualMigrationClearScrobbleErrors);

    protected override async Task ExecuteAsync(DataContext context, ILogger logger)
    {
        var deleted = await context.ScrobbleError
            .Where(e => e.ScrobbleEvent == null)
            .ExecuteDeleteAsync();

        logger.LogDebug("Removed {Deleted} scrobble errors", deleted);
    }
}
