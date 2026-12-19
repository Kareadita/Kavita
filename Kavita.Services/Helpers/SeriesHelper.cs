using System.Collections.Generic;
using System.Linq;
using Kavita.Common.Extensions;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Parser;

namespace Kavita.Services.Helpers;

public static class SeriesHelper
{
    /// <summary>
    /// Given a parsedSeries checks if any of the names match against said Series and the format matches
    /// </summary>
    /// <param name="series"></param>
    /// <param name="parsedInfoKey"></param>
    /// <returns></returns>
    public static bool FindSeries(Series series, ParsedSeries parsedInfoKey)
    {
        return series.MatchesParsedSeries(parsedInfoKey);
    }

    /// <summary>
    /// Removes all instances of missingSeries' Series from existingSeries Collection. Existing series is updated by
    /// reference and the removed element count is returned.
    /// </summary>
    /// <param name="existingSeries">Existing Series in DB</param>
    /// <param name="missingSeries">Series not found on disk or can't be parsed</param>
    /// <param name="removeCount"></param>
    /// <returns>the updated existingSeries</returns>
    public static IEnumerable<Series> RemoveMissingSeries(IList<Series> existingSeries, IEnumerable<Series> missingSeries, out int removeCount)
    {
        var existingCount = existingSeries.Count;
        var missingList = missingSeries.ToList();

        existingSeries = existingSeries.Where(
            s => !missingList.Exists(
                m => m.NormalizedName.Equals(s.NormalizedName) && m.Format == s.Format)).ToList();

        removeCount = existingCount -  existingSeries.Count;

        return existingSeries;
    }

    /// <summary>
    /// Raises the series' age rating to its highest rated chapter, even when the rating is locked, so an issue is never
    /// rated above its series. Volumes and chapters must be loaded
    /// </summary>
    /// <remarks>This is required for proper issue-level filtering</remarks>
    /// <returns>The chapter that raised the rating, or null when it was already high enough</returns>
    public static Chapter? RaiseAgeRatingToChapters(Series series)
    {
        var highest = series.Volumes.SelectMany(v => v.Chapters).MaxBy(c => c.AgeRating);
        if (highest == null || highest.AgeRating <= series.Metadata.AgeRating) return null;

        series.Metadata.AgeRating = highest.AgeRating;
        return highest;
    }
}
