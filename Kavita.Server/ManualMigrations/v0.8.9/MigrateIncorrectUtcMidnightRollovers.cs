using System;
using System.Linq;
using System.Threading.Tasks;
using Kavita.Common.Extensions;
using Kavita.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.ManualMigrations.v0._8._9;

public class MigrateIncorrectUtcTimes: ManualMigration
{
    private const int BatchSize = 1000;
    protected override string MigrationName { get; } = nameof(MigrateIncorrectUtcTimes);

    protected override async Task ExecuteAsync(DataContext context, ILogger logger)
    {
        var skip = 0;
        var correctedEntries = 0;

        while (true)
        {
            var batch = await context.AppUserReadingSession
                .Where(s => s.EndTime != null && s.EndTimeUtc != null)
                .OrderBy(s => s.Id)
                .Skip(skip)
                .Take(BatchSize)
                .ToListAsync();

            if (batch.Count == 0)
                break;

            foreach (var session in batch)
            {
                if (session.EndTimeUtc == null || session.EndTime == null)
                {
                    continue;
                }

                var corrected = false;

                var wantedUtc = session.EndTime.Value.ToUtcSafe();
                if (session.EndTimeUtc != wantedUtc)
                {
                    session.EndTimeUtc = wantedUtc;
                    context.Entry(session).State = EntityState.Modified;

                    corrected = true;
                }

                var wantedStartUtc = session.StartTime.ToUtcSafe();
                if (TimeZoneInfo.Local.IsInvalidTime(session.StartTime) && session.StartTimeUtc != wantedStartUtc)
                {
                    session.StartTimeUtc = wantedStartUtc;
                    context.Entry(session).State = EntityState.Modified;

                    corrected = true;
                }

                if (corrected)
                    correctedEntries++;
            }

            await context.SaveChangesAsync();

            skip += BatchSize;
        }

        logger.LogInformation("Corrected {Count} session records", correctedEntries);
    }
}
