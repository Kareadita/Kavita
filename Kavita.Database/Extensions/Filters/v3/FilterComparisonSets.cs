using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using static Kavita.Models.DTOs.Filtering.v2.FilterComparison;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// The comparisons a field table row offers, shared by every entity's table
/// </summary>
public static class FilterComparisonSets
{
    public static readonly FilterComparison[] Text = [Equal, NotEqual, BeginsWith, EndsWith, Matches];
    public static readonly FilterComparison[] Number = [Equal, NotEqual, GreaterThan, GreaterThanEqual, LessThan, LessThanEqual];
    public static readonly FilterComparison[] InList = [Equal, NotEqual, Contains, NotContains];
    public static readonly FilterComparison[] Empty = [IsEmpty, IsNotEmpty];
    public static readonly FilterComparison[] IdList = [.. InList, MustContains, .. Empty];
    public static readonly FilterComparison[] Date = [.. Number, IsBefore, IsAfter];
    public static readonly FilterComparison[] RelativeDate = [.. Date, IsInLast, IsNotInLast];

    /// <summary>
    /// The comparison the catalogue offers in place of one that matches the same rows, or the comparison itself.
    /// The validator still accepts both, for old links and API clients
    /// </summary>
    public static FilterComparison Offered(FilterValueType valueType, FilterComparison comparison)
    {
        return (valueType, comparison) switch
        {
            (FilterValueType.IdList or FilterValueType.EnumList or FilterValueType.TextList, Equal) => Contains,
            (FilterValueType.IdList or FilterValueType.EnumList or FilterValueType.TextList, NotEqual) => NotContains,
            (FilterValueType.Date or FilterValueType.Year, GreaterThan) => IsAfter,
            (FilterValueType.Date or FilterValueType.Year, LessThan) => IsBefore,
            (FilterValueType.Days, IsAfter) => GreaterThan,
            (FilterValueType.Days, IsBefore) => LessThan,
            _ => comparison,
        };
    }
}
