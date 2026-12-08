using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kavita.Database;
using Kavita.Models.Entities.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.ManualMigrations.v0._9._2;

/// <summary>
/// Archive, image and PDF chapters are now announced to a Kobo as EPUB3FL instead of KEPUB. A Kobo keeps the format a book
/// was first announced with, even through a changed entitlement, so dropping these chapters from each sync point makes the
/// next sync send them as new entitlements (same ids, so reading progress is kept)
/// </summary>
/// <remarks>This only affected Nightly users</remarks>
public class ManualMigrateKoboFixedLayoutReannounce : ManualMigration
{
    private const int BatchSize = 1000;
    private static readonly MangaFormat[] FixedLayoutFormats = [MangaFormat.Archive, MangaFormat.Image, MangaFormat.Pdf];

    protected override string MigrationName => nameof(ManualMigrateKoboFixedLayoutReannounce);

    protected override async Task ExecuteAsync(DataContext context, ILogger logger)
    {
        var syncPoints = await context.KoboSyncPoints.ToListAsync();
        var reannounced = 0;

        foreach (var syncPoint in syncPoints)
        {
            var fixedLayoutIds = new HashSet<int>();
            foreach (var batch in syncPoint.ChapterIds.Chunk(BatchSize))
            {
                var ids = await context.Chapter
                    .Where(c => batch.Contains(c.Id) && FixedLayoutFormats.Contains(c.Volume.Series.Format))
                    .Select(c => c.Id)
                    .ToListAsync();
                fixedLayoutIds.UnionWith(ids);
            }

            if (fixedLayoutIds.Count == 0) continue;

            syncPoint.ChapterIds = syncPoint.ChapterIds.Where(id => !fixedLayoutIds.Contains(id)).ToList();
            // The paging index points into the pending list, which these chapters now rejoin
            syncPoint.ChapterIndex = 0;
            reannounced += fixedLayoutIds.Count;
        }

        await context.SaveChangesAsync();

        logger.LogInformation("Marked {Count} Kobo chapters across {SyncPoints} sync points to be announced again as fixed layout",
            reannounced, syncPoints.Count);
    }
}
