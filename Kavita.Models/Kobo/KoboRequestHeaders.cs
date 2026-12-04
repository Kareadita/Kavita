namespace Kavita.Models.Kobo;
#nullable enable

public sealed record KoboRequestHeaders(
    string DeviceId,
    string? DeviceModel,
    string? PlatformId,
    string? AppVersion,
    string? DeviceOs,
    string? DeviceOsVersion,
    string? AffiliateName,
    string? UserAgent);
