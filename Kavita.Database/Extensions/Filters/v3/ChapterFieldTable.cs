using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Filtering;
using static Kavita.Models.DTOs.Filtering.v2.FilterComparison;
using static Kavita.Models.DTOs.Filtering.v3.FilterFieldCategory;

namespace Kavita.Database.Extensions.Filters.v3;

public static class ChapterFieldTable
{
    private static readonly FilterComparison[] Text = [Equal, NotEqual, BeginsWith, EndsWith, Matches];
    private static readonly FilterComparison[] Number = [Equal, NotEqual, GreaterThan, GreaterThanEqual, LessThan, LessThanEqual];
    private static readonly FilterComparison[] InList = [Equal, NotEqual, Contains, NotContains];
    private static readonly FilterComparison[] Empty = [IsEmpty, IsNotEmpty];
    private static readonly FilterComparison[] IdList = [.. InList, MustContains, .. Empty];
    private static readonly FilterComparison[] Date = [.. Number, IsBefore, IsAfter];

    public static readonly FrozenDictionary<ChapterFilterField, FilterFieldDefinition> Rows = new Dictionary<ChapterFilterField, FilterFieldDefinition>
    {
        [ChapterFilterField.Title] = Row(ChapterFilterField.Title, Details, FilterValueType.Text, [.. Text, .. Empty]),
        [ChapterFilterField.Summary] = Row(ChapterFilterField.Summary, Details, FilterValueType.Text, [.. Text, .. Empty]),
        [ChapterFilterField.ReleaseDate] = Row(ChapterFilterField.ReleaseDate, Details, FilterValueType.Date, [.. Date, .. Empty]),
        [ChapterFilterField.Language] = Row(ChapterFilterField.Language, Details, FilterValueType.TextList,
            [.. InList, Matches, .. Empty], FilterOptionSource.Search),
        [ChapterFilterField.Pages] = Row(ChapterFilterField.Pages, Details, FilterValueType.Number, Number),
        [ChapterFilterField.IsSpecial] = Row(ChapterFilterField.IsSpecial, Details, FilterValueType.Boolean, [Equal]),
        [ChapterFilterField.Isbn] = Row(ChapterFilterField.Isbn, Details, FilterValueType.Text, [.. Text, .. Empty]),
        [ChapterFilterField.DateAdded] = Row(ChapterFilterField.DateAdded, Details, FilterValueType.Date, Date),
        [ChapterFilterField.Writers] = Person(ChapterFilterField.Writers, People, PersonRole.Writer),
        [ChapterFilterField.Penciller] = Person(ChapterFilterField.Penciller, People, PersonRole.Penciller),
        [ChapterFilterField.Inker] = Person(ChapterFilterField.Inker, People, PersonRole.Inker),
        [ChapterFilterField.Colorist] = Person(ChapterFilterField.Colorist, People, PersonRole.Colorist),
        [ChapterFilterField.Letterer] = Person(ChapterFilterField.Letterer, People, PersonRole.Letterer),
        [ChapterFilterField.CoverArtist] = Person(ChapterFilterField.CoverArtist, People, PersonRole.CoverArtist),
        [ChapterFilterField.Editor] = Person(ChapterFilterField.Editor, People, PersonRole.Editor),
        [ChapterFilterField.Translators] = Person(ChapterFilterField.Translators, People, PersonRole.Translator),
        [ChapterFilterField.Publisher] = Person(ChapterFilterField.Publisher, Publishing, PersonRole.Publisher),
        [ChapterFilterField.Imprint] = Person(ChapterFilterField.Imprint, Publishing, PersonRole.Imprint),
        [ChapterFilterField.Characters] = Person(ChapterFilterField.Characters, Story, PersonRole.Character),
        [ChapterFilterField.Team] = Person(ChapterFilterField.Team, Story, PersonRole.Team),
        [ChapterFilterField.Location] = Person(ChapterFilterField.Location, Story, PersonRole.Location),
        [ChapterFilterField.StoryArc] = Row(ChapterFilterField.StoryArc, Story, FilterValueType.Text, [.. Text, .. Empty]),
        [ChapterFilterField.SeriesGroup] = Row(ChapterFilterField.SeriesGroup, Story, FilterValueType.Text, [.. Text, .. Empty]),
        [ChapterFilterField.Genres] = Row(ChapterFilterField.Genres, GenresAndTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [ChapterFilterField.Tags] = Row(ChapterFilterField.Tags, GenresAndTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [ChapterFilterField.ReadingLists] = Row(ChapterFilterField.ReadingLists, GenresAndTags, FilterValueType.IdList, IdList, FilterOptionSource.Search),
        [ChapterFilterField.UserRating] = Row(ChapterFilterField.UserRating, Ratings, FilterValueType.Number, [.. Number, .. Empty]) with { HasHint = true },
        [ChapterFilterField.AverageRating] = Row(ChapterFilterField.AverageRating, Ratings, FilterValueType.Number, [.. Number, .. Empty])
            with { HasHint = true, RequiresKavitaPlus = true },
        [ChapterFilterField.ReadProgress] = Row(ChapterFilterField.ReadProgress, Reading, FilterValueType.Number, Number) with { HasHint = true },
        [ChapterFilterField.ReadingDate] = Row(ChapterFilterField.ReadingDate, Reading, FilterValueType.Date, Date) with { HasHint = true },
        [ChapterFilterField.ReadLast] = Row(ChapterFilterField.ReadLast, Reading, FilterValueType.Days, Date) with { HasHint = true },
        [ChapterFilterField.HasBookmark] = Row(ChapterFilterField.HasBookmark, Reading, FilterValueType.Boolean, [Equal]),
    }.ToFrozenDictionary();

    public static readonly FrozenDictionary<string, FilterFieldDefinition> ByKey = Rows.Values.ToFrozenDictionary(row => row.Key);

    private static FilterFieldDefinition Person(ChapterFilterField field, FilterFieldCategory category, PersonRole role)
    {
        return Row(field, category, FilterValueType.IdList, IdList, FilterOptionSource.Search) with { Role = role };
    }

    private static FilterFieldDefinition Row(ChapterFilterField field, FilterFieldCategory category, FilterValueType valueType,
        FilterComparison[] comparisons, FilterOptionSource options = FilterOptionSource.None)
    {
        return new FilterFieldDefinition(ChapterFieldKeys.Fields[field], category, valueType, comparisons.ToFrozenSet(), options);
    }
}
