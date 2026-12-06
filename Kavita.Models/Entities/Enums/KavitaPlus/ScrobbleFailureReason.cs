namespace Kavita.Models.Entities.Enums.KavitaPlus;

/// <summary>
/// Why a scrobble could not be applied.
/// </summary>
public enum ScrobbleFailureReason
{
    None = 0,
    Unknown = 1,

    #region Retry next scrobble sync

    RateLimited = 10,
    ProviderUnavailable = 11,

    #endregion

    #region Create scrobble error

    InvalidAuthenticationToken = 20,
    UnknownSeries = 21,
    LicenseInvalid = 22,
    FeatureUnsupported = 30,

    #endregion

    #region Kavita(+) bug

    InvalidRequest = 40,
    ProviderRejectedRequest = 41,
    MalformedProviderResponse = 42,
    InternalError = 50,

    #endregion

}
