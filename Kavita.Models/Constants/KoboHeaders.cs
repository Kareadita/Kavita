namespace Kavita.Models.Constants;

public static class KoboHeaders
{

    public const string KoboSyncToken = "x-kobo-synctoken";
    public const string KoboUserKey = "X-Kobo-userkey";
    public const string KoboSync = "X-Kobo-sync";
    public const string KoboDeviceId = "X-Kobo-deviceid";
    public const string KoboApiToken = "x-kobo-apitoken";
    public const string KoboDeviceModel = "x-kobo-devicemodel";
    public const string KoboPlatformId = "x-kobo-platformid";
    public const string KoboAppVersion = "x-kobo-appversion";
    public const string KoboDeviceOs = "x-kobo-deviceos";
    public const string KoboDeviceOsVersion = "x-kobo-deviceosversion";
    public const string KoboAffiliateName = "x-kobo-affiliatename";
    /// <summary>
    /// Query parameter Kavita adds to a book's download URL so the download knows which Kobo asked
    /// </summary>
    public const string KoboDeviceIdQuery = "koboDeviceId";

}
