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

public static class AnnotationFieldTable
{
    public static readonly FrozenDictionary<AnnotationFilterField, FilterFieldDefinition> Rows = new Dictionary<AnnotationFilterField, FilterFieldDefinition>
    {
        [AnnotationFilterField.Owner] = Row(AnnotationFilterField.Owner, FilterValueType.IdList, [.. InList, MustContains], FilterOptionSource.Search),
        [AnnotationFilterField.Library] = Row(AnnotationFilterField.Library, FilterValueType.IdList, [.. InList, MustContains], FilterOptionSource.Search),
        [AnnotationFilterField.Spoiler] = Row(AnnotationFilterField.Spoiler, FilterValueType.Boolean, [Equal], FilterOptionSource.Inline),
        [AnnotationFilterField.HighlightSlot] = Row(AnnotationFilterField.HighlightSlot, FilterValueType.IdList, [.. InList, MustContains], FilterOptionSource.Search),
        [AnnotationFilterField.Selection] = Row(AnnotationFilterField.Selection, FilterValueType.Text, Text),
        [AnnotationFilterField.Comment] = Row(AnnotationFilterField.Comment, FilterValueType.Text, Text),
        [AnnotationFilterField.Series] = Row(AnnotationFilterField.Series, FilterValueType.IdList, [.. InList, MustContains], FilterOptionSource.Search),
        [AnnotationFilterField.Likes] = Row(AnnotationFilterField.Likes, FilterValueType.Number, Number),
        [AnnotationFilterField.LikedBy] = Row(AnnotationFilterField.LikedBy, FilterValueType.IdList, [.. InList, MustContains], FilterOptionSource.Search),
    }.ToFrozenDictionary();

    public static readonly FrozenDictionary<string, FilterFieldDefinition> ByKey = Rows.Values.ToFrozenDictionary(row => row.Key);

    private static FilterFieldDefinition Row(AnnotationFilterField field, FilterValueType valueType, FilterComparison[] comparisons,
        FilterOptionSource options = FilterOptionSource.None)
    {
        return new FilterFieldDefinition(AnnotationFieldKeys.Fields[field], Details, valueType, comparisons.ToFrozenSet(), options);
    }
}
