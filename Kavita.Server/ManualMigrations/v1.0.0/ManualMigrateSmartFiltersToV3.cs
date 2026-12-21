using System;
using System.Threading.Tasks;
using Kavita.Database;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Services.Helpers.SmartFilter;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.ManualMigrations.v1._0._0;

/// <summary>
/// v1.0.0 stores Series and Reading List smart filters as v3. Other entities stay on v2
/// </summary>
public class ManualMigrateSmartFiltersToV3 : ManualMigration
{
    protected override string MigrationName => nameof(ManualMigrateSmartFiltersToV3);

    protected override async Task ExecuteAsync(DataContext context, ILogger logger)
    {
        var filters = await context.AppUserSmartFilter.Include(f => f.AppUser).ToListAsync();
        var updatedCount = 0;

        foreach (var filter in filters)
        {
            if (StoredSmartFilterHelper.IsV3(filter.Filter)) continue;

            try
            {
                var decoded = SmartFilterHelper.Decode(filter.Filter);
                // Saving over a filter of another type used to keep the old type
                filter.EntityType = decoded.EntityType;
                if (!FilterV2ToV3Converter.IsConvertible(decoded)) continue;

                var converted = FilterV2ToV3Converter.Convert(decoded);
                FilterV3Validator.Validate(converted);
                converted.Name = filter.Name;
                filter.Filter = SmartFilterV3Encoder.Encode(converted);
                updatedCount++;

                if (decoded is SeriesFilterV2Dto series && FilterV2ToV3Converter.RewritesOr(series))
                {
                    logger.LogWarning("[ManualMigrateSmartFiltersToV3] Smart filter {FilterName} of {UserName} matched any of its rules. Want to Read, Collection and Library rules are now always required. Open /all-filters to check it",
                        filter.Name, filter.AppUser.UserName);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "[ManualMigrateSmartFiltersToV3] Smart filter {FilterName} of {UserName} could not be converted and was left as is. Open /all-filters to recreate it",
                    filter.Name, filter.AppUser.UserName);
            }
        }

        await context.SaveChangesAsync();

        logger.LogInformation("[ManualMigrateSmartFiltersToV3] Updated {Count} smart filter(s)", updatedCount);
    }
}
