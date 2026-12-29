using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Filtering;
using static Kavita.Database.Extensions.Filters.v3.FilterComparisonSets;
using static Kavita.Models.DTOs.Filtering.v2.FilterComparison;
using static Kavita.Models.DTOs.Filtering.v3.FilterFieldCategory;

namespace Kavita.Database.Extensions.Filters.v3;

public static class SeriesFieldTable
{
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
            [.. RelativeDate, .. Empty]),
        [SeriesFilterField.Writers] = Person(SeriesFilterField.Writers, People, PersonRole.Writer),
        [SeriesFilterField.Penciller] = Person(SeriesFilterField.Penciller, People, PersonRole.Penciller),
        [SeriesFilterField.Inker] = Person(SeriesFilterField.Inker, People, PersonRole.Inker),
        [SeriesFilterField.Colorist] = Person(SeriesFilterField.Colorist, People, PersonRole.Colorist),
        [SeriesFilterField.Letterer] = Person(SeriesFilterField.Letterer, People, PersonRole.Letterer),
        [SeriesFilterField.CoverArtist] = Person(SeriesFilterField.CoverArtist, People, PersonRole.CoverArtist),
        [SeriesFilterField.Editor] = Person(SeriesFilterField.Editor, People, PersonRole.Editor),
        [SeriesFilterField.Translators] = Person(SeriesFilterField.Translators, People, PersonRole.Translator),
        [SeriesFilterField.Publisher] = Person(SeriesFilterField.Publisher, Publishing, PersonRole.Publisher),
        [SeriesFilterField.Imprint] = Person(SeriesFilterField.Imprint, Publishing, PersonRole.Imprint),
        [SeriesFilterField.Characters] = Person(SeriesFilterField.Characters, Story, PersonRole.Character),
        [SeriesFilterField.Team] = Person(SeriesFilterField.Team, Story, PersonRole.Team),
        [SeriesFilterField.Location] = Person(SeriesFilterField.Location, Story, PersonRole.Location),
        [SeriesFilterField.Genres] = Row(SeriesFilterField.Genres, GenresAndTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [SeriesFilterField.Tags] = Row(SeriesFilterField.Tags, GenresAndTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [SeriesFilterField.CollectionTags] = Row(SeriesFilterField.CollectionTags, GenresAndTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [SeriesFilterField.UserRating] = Row(SeriesFilterField.UserRating, Ratings, FilterValueType.Number, [.. Number, .. Empty]) with { HasHint = true },
        [SeriesFilterField.AverageRating] = Row(SeriesFilterField.AverageRating, Ratings, FilterValueType.Number, [.. Number, .. Empty])
            with { HasHint = true, RequiresKavitaPlus = true },
        [SeriesFilterField.ReadProgress] = Row(SeriesFilterField.ReadProgress, Reading, FilterValueType.Number, Number) with { HasHint = true },
        [SeriesFilterField.ReadTime] = Row(SeriesFilterField.ReadTime, Reading, FilterValueType.Number, Number) with { HasHint = true },
        [SeriesFilterField.ReadingDate] = Row(SeriesFilterField.ReadingDate, Reading, FilterValueType.Date, Date) with { HasHint = true },
        [SeriesFilterField.ReadLast] = Row(SeriesFilterField.ReadLast, Reading, FilterValueType.Days, Date) with { HasHint = true },
        [SeriesFilterField.WantToRead] = Row(SeriesFilterField.WantToRead, Reading, FilterValueType.Boolean, [Equal], FilterOptionSource.Inline),
        [SeriesFilterField.Path] = Row(SeriesFilterField.Path, Files, FilterValueType.Text, Text),
        [SeriesFilterField.FilePath] = Row(SeriesFilterField.FilePath, Files, FilterValueType.Text, Text),
        [SeriesFilterField.FileSize] = Row(SeriesFilterField.FileSize, Files, FilterValueType.FileSize,
            [Equal, GreaterThan, GreaterThanEqual, LessThan, LessThanEqual]) with { HasHint = true },

        #region V3 Only

        [SeriesFilterField.Missing] = V3Row(SeriesFilterField.Missing, Other, FilterValueType.FieldList, [Contains, MustContains], FilterOptionSource.Inline),
        [SeriesFilterField.Series] = V3Row(SeriesFilterField.Series, Details, FilterValueType.IdList, InList, FilterOptionSource.Search),
        [SeriesFilterField.People] = V3Row(SeriesFilterField.People, People, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [SeriesFilterField.ChapterCount] = V3Row(SeriesFilterField.ChapterCount, Details, FilterValueType.Number, Number),
        [SeriesFilterField.Pages] = V3Row(SeriesFilterField.Pages, Details, FilterValueType.Number, Number),
        [SeriesFilterField.DateAdded] = V3Row(SeriesFilterField.DateAdded, Details, FilterValueType.Date, RelativeDate),
        [SeriesFilterField.LastChapterAdded] = V3Row(SeriesFilterField.LastChapterAdded, Details, FilterValueType.Date, [.. RelativeDate, .. Empty]),
        [SeriesFilterField.ReadingLists] = V3Row(SeriesFilterField.ReadingLists, GenresAndTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [SeriesFilterField.CommunityRating] = V3Row(SeriesFilterField.CommunityRating, Ratings, FilterValueType.Number, [.. Number, .. Empty])
            with { HasHint = true },
        [SeriesFilterField.IsMatched] = KavitaPlus(SeriesFilterField.IsMatched, FilterValueType.Boolean, [Equal], FilterOptionSource.Inline),
        [SeriesFilterField.Provider] = KavitaPlus(SeriesFilterField.Provider, FilterValueType.EnumList, InList, FilterOptionSource.Inline),
        [SeriesFilterField.HasExternalReviews] = KavitaPlus(SeriesFilterField.HasExternalReviews, FilterValueType.Boolean, [Equal], FilterOptionSource.Inline),
        [SeriesFilterField.HasRecommendations] = KavitaPlus(SeriesFilterField.HasRecommendations, FilterValueType.Boolean, [Equal], FilterOptionSource.Inline),
        [SeriesFilterField.MatchFailed] = KavitaPlus(SeriesFilterField.MatchFailed, FilterValueType.Boolean, [Equal], FilterOptionSource.Inline)
            with { AdminOnly = true },
        [SeriesFilterField.MetadataExpires] = KavitaPlus(SeriesFilterField.MetadataExpires, FilterValueType.Date, Date)
            with { AdminOnly = true, HasHint = true },

        #endregion
    }.ToFrozenDictionary();

    public static readonly FrozenDictionary<string, FilterFieldDefinition> ByKey = Rows.Values.ToFrozenDictionary(row => row.Key);

    public static readonly FrozenSet<string> MissingOptions = Rows
        .Where(row => row.Key != SeriesFilterField.Missing && !row.Value.AdminOnly && row.Value.Comparisons.Contains(IsEmpty))
        .Select(row => row.Value.Key)
        .ToFrozenSet();

    public static readonly FrozenSet<SeriesSortField> KavitaPlusSorts =
        new[] { SeriesSortField.AverageRating, SeriesSortField.MetadataExpires }.ToFrozenSet();

    public static readonly FrozenSet<SeriesSortField> AdminOnlySorts = new[] { SeriesSortField.MetadataExpires }.ToFrozenSet();

    #region V3 Only

    public static readonly FrozenSet<SeriesSortField> V3OnlySorts =
        new[]
        {
            SeriesSortField.CommunityRating, SeriesSortField.MetadataExpires, SeriesSortField.Pages, SeriesSortField.WordCount,
            SeriesSortField.ChapterCount,
        }.ToFrozenSet();

    private static FilterFieldDefinition KavitaPlus(SeriesFilterField field, FilterValueType valueType, FilterComparison[] comparisons,
        FilterOptionSource options = FilterOptionSource.None)
    {
        return V3Row(field, FilterFieldCategory.KavitaPlus, valueType, comparisons, options) with { RequiresKavitaPlus = true };
    }

    private static FilterFieldDefinition V3Row(SeriesFilterField field, FilterFieldCategory category, FilterValueType valueType,
        FilterComparison[] comparisons, FilterOptionSource options = FilterOptionSource.None)
    {
        return Row(field, category, valueType, comparisons, options) with { V3Only = true };
    }

    #endregion

    private static FilterFieldDefinition Person(SeriesFilterField field, FilterFieldCategory category, PersonRole role)
    {
        return Row(field, category, FilterValueType.IdList, IdList, FilterOptionSource.Search) with { Role = role };
    }

    private static FilterFieldDefinition Row(SeriesFilterField field, FilterFieldCategory category, FilterValueType valueType,
        FilterComparison[] comparisons, FilterOptionSource options = FilterOptionSource.None)
    {
        return new FilterFieldDefinition(SeriesFieldKeys.Fields[field], category, valueType, comparisons.ToFrozenSet(), options);
    }
}
