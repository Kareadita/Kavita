using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.SortFields;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// The string keys saved filters use for Series fields and sorts
/// </summary>
/// <remarks>Keys are stored in users' saved filters. Never rename one; add a new key instead</remarks>
public static class SeriesFieldKeys
{
    public static readonly FrozenDictionary<SeriesFilterField, string> Fields = new Dictionary<SeriesFilterField, string>
    {
        [SeriesFilterField.Summary] = "series.summary",
        [SeriesFilterField.SeriesName] = "series.name",
        [SeriesFilterField.PublicationStatus] = "series.publicationStatus",
        [SeriesFilterField.Languages] = "series.languages",
        [SeriesFilterField.AgeRating] = "series.ageRating",
        [SeriesFilterField.UserRating] = "series.userRating",
        [SeriesFilterField.Tags] = "series.tags",
        [SeriesFilterField.CollectionTags] = "series.collections",
        [SeriesFilterField.Translators] = "series.translators",
        [SeriesFilterField.Characters] = "series.characters",
        [SeriesFilterField.Publisher] = "series.publishers",
        [SeriesFilterField.Editor] = "series.editors",
        [SeriesFilterField.CoverArtist] = "series.coverArtists",
        [SeriesFilterField.Letterer] = "series.letterers",
        [SeriesFilterField.Colorist] = "series.colorists",
        [SeriesFilterField.Inker] = "series.inkers",
        [SeriesFilterField.Penciller] = "series.pencillers",
        [SeriesFilterField.Writers] = "series.writers",
        [SeriesFilterField.Genres] = "series.genres",
        [SeriesFilterField.Libraries] = "series.libraries",
        [SeriesFilterField.ReadProgress] = "series.readProgress",
        [SeriesFilterField.Formats] = "series.formats",
        [SeriesFilterField.ReleaseYear] = "series.releaseYear",
        [SeriesFilterField.ReadTime] = "series.readTime",
        [SeriesFilterField.Path] = "series.path",
        [SeriesFilterField.FilePath] = "series.filePath",
        [SeriesFilterField.WantToRead] = "series.wantToRead",
        [SeriesFilterField.ReadingDate] = "series.readingDate",
        [SeriesFilterField.AverageRating] = "series.averageRating",
        [SeriesFilterField.Imprint] = "series.imprints",
        [SeriesFilterField.Team] = "series.teams",
        [SeriesFilterField.Location] = "series.locations",
        [SeriesFilterField.ReadLast] = "series.readLast",
        [SeriesFilterField.FileSize] = "series.fileSize",
    }.ToFrozenDictionary();

    public static readonly FrozenDictionary<string, SeriesFilterField> FieldsByKey =
        Fields.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);

    public static readonly FrozenDictionary<SeriesSortField, string> Sorts = new Dictionary<SeriesSortField, string>
    {
        [SeriesSortField.SortName] = "series.sortName",
        [SeriesSortField.CreatedDate] = "series.created",
        [SeriesSortField.LastModifiedDate] = "series.lastModified",
        [SeriesSortField.LastChapterAdded] = "series.lastChapterAdded",
        [SeriesSortField.TimeToRead] = "series.timeToRead",
        [SeriesSortField.ReleaseYear] = "series.releaseYear",
        [SeriesSortField.ReadProgress] = "series.readProgress",
        [SeriesSortField.AverageRating] = "series.averageRating",
        [SeriesSortField.Random] = "series.random",
        [SeriesSortField.UserRating] = "series.userRating",
        [SeriesSortField.UnreadChapterCount] = "series.unreadChapterCount",
    }.ToFrozenDictionary();

    public static readonly FrozenDictionary<string, SeriesSortField> SortsByKey =
        Sorts.ToFrozenDictionary(kv => kv.Value, kv => kv.Key);
}
