using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.Extensions;

public static class AgeRatingExtensions
{
    internal static bool IsAllowedBy(this AgeRating rating, AgeRestriction restriction) =>
        restriction.AgeRating == AgeRating.NotApplicable ||
        (rating <= restriction.AgeRating && (restriction.IncludeUnknowns || rating != AgeRating.Unknown));

    public static AgeRating MostRestrictive(this AgeRating a, AgeRating b)
    {
        if (a == AgeRating.NotApplicable) return b;
        if (b == AgeRating.NotApplicable) return a;
        return a < b ? a : b;
    }
}
