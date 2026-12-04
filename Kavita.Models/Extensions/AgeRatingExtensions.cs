using Kavita.Models.Entities.Enums;

namespace Kavita.Models.Extensions;

public static class AgeRatingExtensions
{
    public static AgeRating MostRestrictive(this AgeRating a, AgeRating b)
    {
        if (a == AgeRating.NotApplicable) return b;
        if (b == AgeRating.NotApplicable) return a;
        return a < b ? a : b;
    }
}
