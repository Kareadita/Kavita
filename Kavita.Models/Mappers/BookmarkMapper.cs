using AlephMapper;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.Entities.User;

namespace Kavita.Models.Mappers;

public static partial class BookmarkMapper
{
    [Projectable(NullConditionalRewrite = NullConditionalRewrite.Rewrite)]
    public static BookmarkDto ToSeriesBookmarkDto(BookmarkSeriesPair source) => new()
    {
        Id = source.Bookmark.Id,
        ChapterId = source.Bookmark.ChapterId,
        Page = source.Bookmark.Page,
        Series = source.Series?.ToDto(0),
        SeriesId = source.Bookmark.SeriesId,
        VolumeId = source.Bookmark.VolumeId,
    };

    [Projectable(NullConditionalRewrite = NullConditionalRewrite.Rewrite)]
    public static BookmarkDto ToDto(AppUserBookmark source) => new()
    {
        Id = source.Id,
        ChapterId = source.ChapterId,
        ChapterTitle = source.ChapterTitle,
        ImageOffset = source.ImageOffset,
        Page = source.Page,
        Series = source.Series?.ToDto(0),
        SeriesId = source.SeriesId,
        VolumeId = source.VolumeId,
        XPath = source.XPath
    };
}
