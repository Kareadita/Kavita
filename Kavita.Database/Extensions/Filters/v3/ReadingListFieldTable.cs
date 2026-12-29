using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Filtering;
using static Kavita.Database.Extensions.Filters.v3.FilterComparisonSets;
using static Kavita.Models.DTOs.Filtering.v3.FilterFieldCategory;

namespace Kavita.Database.Extensions.Filters.v3;

public static class ReadingListFieldTable
{
    public static readonly FrozenDictionary<ReadingListFilterField, FilterFieldDefinition> Rows = new Dictionary<ReadingListFilterField, FilterFieldDefinition>
    {
        [ReadingListFilterField.Title] = Row(ReadingListFilterField.Title, Details, FilterValueType.Text, Text),
        [ReadingListFilterField.ReleaseYear] = Row(ReadingListFilterField.ReleaseYear, Details, FilterValueType.Year,
            [.. RelativeDate, .. Empty]),
        [ReadingListFilterField.ItemCount] = Row(ReadingListFilterField.ItemCount, Details, FilterValueType.Number, Number),
        [ReadingListFilterField.MissingItemCount] = Row(ReadingListFilterField.MissingItemCount, Details, FilterValueType.Number, Number),
        [ReadingListFilterField.Provider] = Row(ReadingListFilterField.Provider, Details, FilterValueType.EnumList, InList, FilterOptionSource.Inline),
        [ReadingListFilterField.Owner] = Row(ReadingListFilterField.Owner, Details, FilterValueType.IdList, InList, FilterOptionSource.Search),
        [ReadingListFilterField.Writer] = Person(ReadingListFilterField.Writer, PersonRole.Writer),
        [ReadingListFilterField.Artist] = Person(ReadingListFilterField.Artist, PersonRole.CoverArtist),
        [ReadingListFilterField.Tags] = Row(ReadingListFilterField.Tags, GenresAndTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
    }.ToFrozenDictionary();

    public static readonly FrozenDictionary<string, FilterFieldDefinition> ByKey = Rows.Values.ToFrozenDictionary(row => row.Key);

    private static FilterFieldDefinition Person(ReadingListFilterField field, PersonRole role)
    {
        return Row(field, People, FilterValueType.IdList, IdList, FilterOptionSource.Search) with { Role = role };
    }

    private static FilterFieldDefinition Row(ReadingListFilterField field, FilterFieldCategory category, FilterValueType valueType,
        FilterComparison[] comparisons, FilterOptionSource options = FilterOptionSource.None)
    {
        return new FilterFieldDefinition(ReadingListFieldKeys.Fields[field], category, valueType, comparisons.ToFrozenSet(), options);
    }
}
