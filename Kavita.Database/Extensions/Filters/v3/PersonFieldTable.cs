using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Filtering;
using static Kavita.Database.Extensions.Filters.v3.FilterComparisonSets;
using static Kavita.Models.DTOs.Filtering.v2.FilterComparison;
using static Kavita.Models.DTOs.Filtering.v3.FilterFieldCategory;

namespace Kavita.Database.Extensions.Filters.v3;

public static class PersonFieldTable
{
    public static readonly FrozenDictionary<PersonFilterField, FilterFieldDefinition> Rows = new Dictionary<PersonFilterField, FilterFieldDefinition>
    {
        [PersonFilterField.Name] = Row(PersonFilterField.Name, FilterValueType.Text, Text),
        [PersonFilterField.Role] = Row(PersonFilterField.Role, FilterValueType.EnumList, [.. InList, MustContains], FilterOptionSource.Inline),
        [PersonFilterField.SeriesCount] = Row(PersonFilterField.SeriesCount, FilterValueType.Number, Number),
        [PersonFilterField.ChapterCount] = Row(PersonFilterField.ChapterCount, FilterValueType.Number, Number),
        [PersonFilterField.Library] = Row(PersonFilterField.Library, FilterValueType.IdList, [.. InList, MustContains], FilterOptionSource.Search),
    }.ToFrozenDictionary();

    public static readonly FrozenDictionary<string, FilterFieldDefinition> ByKey = Rows.Values.ToFrozenDictionary(row => row.Key);

    private static FilterFieldDefinition Row(PersonFilterField field, FilterValueType valueType, FilterComparison[] comparisons,
        FilterOptionSource options = FilterOptionSource.None)
    {
        return new FilterFieldDefinition(PersonFieldKeys.Fields[field], Details, valueType, comparisons.ToFrozenSet(), options);
    }
}
