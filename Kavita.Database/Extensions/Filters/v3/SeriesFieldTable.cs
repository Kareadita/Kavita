using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Filtering;
using static Kavita.Models.DTOs.Filtering.v2.FilterComparison;
using static Kavita.Models.DTOs.Filtering.v3.FilterFieldCategory;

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
        [SeriesFilterField.SeriesName] = Row(SeriesFilterField.SeriesName, Details, FilterValueType.Text, Text),
        [SeriesFilterField.Summary] = Row(SeriesFilterField.Summary, Details, FilterValueType.Text, [.. Text, .. Empty]),
        [SeriesFilterField.Languages] = Row(SeriesFilterField.Languages, Details, FilterValueType.TextList,
            [.. InList, MustContains, Matches, .. Empty], FilterOptionSource.Search),
        [SeriesFilterField.PublicationStatus] = Row(SeriesFilterField.PublicationStatus, Details, FilterValueType.EnumList, InList, FilterOptionSource.Inline),
        [SeriesFilterField.AgeRating] = Row(SeriesFilterField.AgeRating, Details, FilterValueType.EnumList,
            [.. Number, Contains, NotContains], FilterOptionSource.Inline),
        [SeriesFilterField.Formats] = Row(SeriesFilterField.Formats, Details, FilterValueType.EnumList, InList, FilterOptionSource.Inline),
        [SeriesFilterField.Libraries] = Row(SeriesFilterField.Libraries, Details, FilterValueType.IdList, InList, FilterOptionSource.Search),
        [SeriesFilterField.ReleaseYear] = Row(SeriesFilterField.ReleaseYear, Details, FilterValueType.Year,
            [.. Number, IsBefore, IsAfter, IsInLast, IsNotInLast, .. Empty]),
        [SeriesFilterField.Writers] = Person(SeriesFilterField.Writers, People),
        [SeriesFilterField.Penciller] = Person(SeriesFilterField.Penciller, People),
        [SeriesFilterField.Inker] = Person(SeriesFilterField.Inker, People),
        [SeriesFilterField.Colorist] = Person(SeriesFilterField.Colorist, People),
        [SeriesFilterField.Letterer] = Person(SeriesFilterField.Letterer, People),
        [SeriesFilterField.CoverArtist] = Person(SeriesFilterField.CoverArtist, People),
        [SeriesFilterField.Editor] = Person(SeriesFilterField.Editor, People),
        [SeriesFilterField.Translators] = Person(SeriesFilterField.Translators, People),
        [SeriesFilterField.Publisher] = Person(SeriesFilterField.Publisher, Publishing),
        [SeriesFilterField.Imprint] = Person(SeriesFilterField.Imprint, Publishing),
        [SeriesFilterField.Characters] = Person(SeriesFilterField.Characters, Story),
        [SeriesFilterField.Team] = Person(SeriesFilterField.Team, Story),
        [SeriesFilterField.Location] = Person(SeriesFilterField.Location, Story),
        [SeriesFilterField.Genres] = Row(SeriesFilterField.Genres, GenresAndTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [SeriesFilterField.Tags] = Row(SeriesFilterField.Tags, GenresAndTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [SeriesFilterField.CollectionTags] = Row(SeriesFilterField.CollectionTags, GenresAndTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [SeriesFilterField.UserRating] = Row(SeriesFilterField.UserRating, Ratings, FilterValueType.Number, [.. Number, .. Empty]) with { HasHint = true },
        [SeriesFilterField.AverageRating] = Row(SeriesFilterField.AverageRating, Ratings, FilterValueType.Number, [.. Number, .. Empty])
            with { HasHint = true, RequiresKavitaPlus = true },
        [SeriesFilterField.ReadProgress] = Row(SeriesFilterField.ReadProgress, Reading, FilterValueType.Number, Number) with { HasHint = true },
        [SeriesFilterField.ReadTime] = Row(SeriesFilterField.ReadTime, Reading, FilterValueType.Number, Number),
        [SeriesFilterField.ReadingDate] = Row(SeriesFilterField.ReadingDate, Reading, FilterValueType.Date, [.. Number, IsBefore, IsAfter]) with { HasHint = true },
        [SeriesFilterField.ReadLast] = Row(SeriesFilterField.ReadLast, Reading, FilterValueType.Days, [.. Number, IsBefore, IsAfter]) with { HasHint = true },
        [SeriesFilterField.WantToRead] = Row(SeriesFilterField.WantToRead, Reading, FilterValueType.Boolean, [Equal]),
        [SeriesFilterField.Path] = Row(SeriesFilterField.Path, Files, FilterValueType.Text, Text),
        [SeriesFilterField.FilePath] = Row(SeriesFilterField.FilePath, Files, FilterValueType.Text, Text),
        [SeriesFilterField.FileSize] = Row(SeriesFilterField.FileSize, Files, FilterValueType.FileSize,
            [Equal, GreaterThan, GreaterThanEqual, LessThan, LessThanEqual]) with { HasHint = true },
        [SeriesFilterField.Missing] = Row(SeriesFilterField.Missing, Other, FilterValueType.FieldList, [Contains, MustContains], FilterOptionSource.Inline),
    }.ToFrozenDictionary();

    public static readonly FrozenDictionary<string, FilterFieldDefinition> ByKey = Rows.Values.ToFrozenDictionary(row => row.Key);

    public static readonly FrozenSet<string> MissingOptions = Rows
        .Where(row => row.Key != SeriesFilterField.Missing && row.Value.Comparisons.Contains(IsEmpty))
        .Select(row => row.Value.Key)
        .ToFrozenSet();

    public static readonly FrozenSet<SeriesSortField> KavitaPlusSorts = new[] { SeriesSortField.AverageRating }.ToFrozenSet();

    private static FilterFieldDefinition Person(SeriesFilterField field, FilterFieldCategory category)
    {
        return Row(field, category, FilterValueType.IdList, IdList, FilterOptionSource.Search);
    }

    private static FilterFieldDefinition Row(SeriesFilterField field, FilterFieldCategory category, FilterValueType valueType,
        FilterComparison[] comparisons, FilterOptionSource options = FilterOptionSource.None)
    {
        return new FilterFieldDefinition(SeriesFieldKeys.Fields[field], category, valueType, comparisons.ToFrozenSet(), options);
    }
}
