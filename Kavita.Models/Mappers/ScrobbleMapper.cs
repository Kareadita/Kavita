using AlephMapper;
using Kavita.Models.DTOs.KavitaPlus.Scrobble;
using Kavita.Models.DTOs.Scrobbling;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Scrobble;
using Kavita.Models.Entities.User;

namespace Kavita.Models.Mappers;

public static partial class ScrobbleMapper
{
    [Projectable]
    public static ScrobbleHoldDto ToHoldDto(ScrobbleHold source) => new()
    {
        SeriesName = source.Series.Name,
        SeriesId = source.SeriesId,
        Created = source.Created,
        CreatedUtc = source.CreatedUtc,
        LibraryId = source.Series.LibraryId
    };

    [Projectable]
    public static ScrobbleEventDto ToEventDto(ScrobbleEvent source) => new()
    {
        Id = source.Id,
        SeriesName = source.Series.Name,
        SeriesId = source.SeriesId,
        LibraryId = source.LibraryId,
        IsProcessed = source.IsProcessed,
        VolumeNumber = source.VolumeNumber,
        ChapterNumber = source.ChapterNumber,
        LastModifiedUtc = source.LastModifiedUtc,
        CreatedUtc = source.CreatedUtc,
        Rating = source.Rating,
        ReadStatus = source.ReadStatus,
        ScrobbleEventType = source.ScrobbleEventType,
        ScrobbleProvider = source.ScrobbleProvider,
        IsErrored = source.IsErrored,
        ErrorDetails = source.ErrorDetails
    };

    [Projectable]
    public static ScrobbleErrorDto ToErrorDto(ScrobbleError source) => new()
    {
        Comment = source.Comment,
        Details = source.Details,
        Provider = source.Provider,
        SeriesId = source.SeriesId,
        ChapterId = source.ChapterId,
        LibraryId = source.LibraryId,
        Created = source.Created
    };

    public static ScrobbleProviderDto ToProviderDto(AppUserScrobbleProvider source) => new()
    {
        Provider = source.Provider,
        UserName = source.UserName,
        AuthenticationToken = source.AuthenticationToken,
        RefreshToken = source.RefreshToken,
        ValidUntilUtc = source.ValidUntilUtc,
        LastSyncedUtc = source.LastSyncedUtc,
        ScrobbleEventGenerationRan = source.ScrobbleEventGenerationRan,
        Settings = source.Settings
    };
}
