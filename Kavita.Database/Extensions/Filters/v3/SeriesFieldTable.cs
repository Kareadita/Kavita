using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Filtering;
using static Kavita.Models.DTOs.Filtering.v2.FilterComparison;

namespace Kavita.Database.Extensions.Filters.v3;

public static class SeriesFieldTable
{
    private static readonly FilterComparison[] Text = [Equal, NotEqual, BeginsWith, EndsWith, Matches];
    private static readonly FilterComparison[] Number = [Equal, NotEqual, GreaterThan, GreaterThanEqual, LessThan, LessThanEqual];
    private static readonly FilterComparison[] InList = [Equal, NotEqual, Contains, NotContains];
    private static readonly FilterComparison[] Empty = [IsEmpty, IsNotEmpty];
    private static readonly FilterComparison[] IdList = [.. InList, MustContains, .. Empty];

    public static readonly FrozenDictionary<SeriesFilterField, FilterFieldDefinition> Rows = new Dictionary<SeriesFilterField, FilterFieldDefinition>
    {
        [SeriesFilterField.SeriesName] = Row(SeriesFilterField.SeriesName, FilterValueType.Text, Text),
        [SeriesFilterField.Summary] = Row(SeriesFilterField.Summary, FilterValueType.Text, [.. Text, .. Empty]),
        [SeriesFilterField.Path] = Row(SeriesFilterField.Path, FilterValueType.Text, Text),
        [SeriesFilterField.FilePath] = Row(SeriesFilterField.FilePath, FilterValueType.Text, Text),
        [SeriesFilterField.Languages] = Row(SeriesFilterField.Languages, FilterValueType.TextList,
            [.. InList, MustContains, Matches, .. Empty], FilterOptionSource.Search),
        [SeriesFilterField.PublicationStatus] = Row(SeriesFilterField.PublicationStatus, FilterValueType.EnumList, InList, FilterOptionSource.Inline),
        [SeriesFilterField.AgeRating] = Row(SeriesFilterField.AgeRating, FilterValueType.EnumList,
            [.. Number, Contains, NotContains], FilterOptionSource.Inline),
        [SeriesFilterField.Formats] = Row(SeriesFilterField.Formats, FilterValueType.EnumList, InList, FilterOptionSource.Inline),
        [SeriesFilterField.Libraries] = Row(SeriesFilterField.Libraries, FilterValueType.IdList, InList, FilterOptionSource.Search),
        [SeriesFilterField.Genres] = Row(SeriesFilterField.Genres, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [SeriesFilterField.Tags] = Row(SeriesFilterField.Tags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [SeriesFilterField.CollectionTags] = Row(SeriesFilterField.CollectionTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [SeriesFilterField.Writers] = Person(SeriesFilterField.Writers),
        [SeriesFilterField.Penciller] = Person(SeriesFilterField.Penciller),
        [SeriesFilterField.Inker] = Person(SeriesFilterField.Inker),
        [SeriesFilterField.Colorist] = Person(SeriesFilterField.Colorist),
        [SeriesFilterField.Letterer] = Person(SeriesFilterField.Letterer),
        [SeriesFilterField.CoverArtist] = Person(SeriesFilterField.CoverArtist),
        [SeriesFilterField.Editor] = Person(SeriesFilterField.Editor),
        [SeriesFilterField.Publisher] = Person(SeriesFilterField.Publisher),
        [SeriesFilterField.Imprint] = Person(SeriesFilterField.Imprint),
        [SeriesFilterField.Translators] = Person(SeriesFilterField.Translators),
        [SeriesFilterField.Characters] = Person(SeriesFilterField.Characters),
        [SeriesFilterField.Team] = Person(SeriesFilterField.Team),
        [SeriesFilterField.Location] = Person(SeriesFilterField.Location),
        [SeriesFilterField.ReleaseYear] = Row(SeriesFilterField.ReleaseYear, FilterValueType.Year,
            [.. Number, IsBefore, IsAfter, IsInLast, IsNotInLast, .. Empty]),
        [SeriesFilterField.UserRating] = Row(SeriesFilterField.UserRating, FilterValueType.Number, [.. Number, .. Empty]),
        [SeriesFilterField.AverageRating] = Row(SeriesFilterField.AverageRating, FilterValueType.Number, [.. Number, .. Empty]),
        [SeriesFilterField.ReadProgress] = Row(SeriesFilterField.ReadProgress, FilterValueType.Number, Number),
        [SeriesFilterField.ReadTime] = Row(SeriesFilterField.ReadTime, FilterValueType.Number, Number),
        [SeriesFilterField.ReadingDate] = Row(SeriesFilterField.ReadingDate, FilterValueType.Date, [.. Number, IsBefore, IsAfter]),
        [SeriesFilterField.ReadLast] = Row(SeriesFilterField.ReadLast, FilterValueType.Days, [.. Number, IsBefore, IsAfter]),
        [SeriesFilterField.FileSize] = Row(SeriesFilterField.FileSize, FilterValueType.FileSize,
            [Equal, GreaterThan, GreaterThanEqual, LessThan, LessThanEqual]),
        [SeriesFilterField.WantToRead] = Row(SeriesFilterField.WantToRead, FilterValueType.Boolean, [Equal]),
        [SeriesFilterField.Missing] = Row(SeriesFilterField.Missing, FilterValueType.FieldList, [Contains, MustContains], FilterOptionSource.Inline),
    }.ToFrozenDictionary();

    public static readonly FrozenDictionary<string, FilterFieldDefinition> ByKey = Rows.Values.ToFrozenDictionary(row => row.Key);

    public static readonly FrozenSet<string> MissingOptions = Rows
        .Where(row => row.Key != SeriesFilterField.Missing && row.Value.Comparisons.Contains(IsEmpty))
        .Select(row => row.Value.Key)
        .ToFrozenSet();

    private static FilterFieldDefinition Person(SeriesFilterField field)
    {
        return Row(field, FilterValueType.IdList, IdList, FilterOptionSource.Search);
    }

    private static FilterFieldDefinition Row(SeriesFilterField field, FilterValueType valueType, FilterComparison[] comparisons,
        FilterOptionSource options = FilterOptionSource.None)
    {
        return new FilterFieldDefinition(SeriesFieldKeys.Fields[field], valueType, comparisons.ToFrozenSet(), options);
    }
}
