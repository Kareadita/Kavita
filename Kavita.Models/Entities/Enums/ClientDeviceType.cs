using System.ComponentModel;

namespace Kavita.Models.Entities.Enums;

public enum ClientDeviceType
{
    [Description("Unknown")]
    Unknown = 0,
    [Description("Web Browser")]
    WebBrowser = 1,
    /// <summary>
    /// WebApp is Kavita's explicit web UI, otherwise a generic browser will be WebBrowser
    /// </summary>
    [Description("Web App")]
    WebApp = 2,
    [Description("KOReader")]
    KoReader = 3,
    [Description("Panels")]
    Panels = 4,
    [Description("Librera")]
    Librera = 5,
    /// <summary>
    /// Generic fallback to anything consuming opds/ url
    /// </summary>
    [Description("OPDS Client")]
    OpdsClient = 6,
    [Description("Kobo")]
    Kobo = 7,
    /// <summary>
    /// Scripts and API tools, such as Postman, curl, Python or PowerShell
    /// </summary>
    [Description("Tooling")]
    Tooling = 8,
}
