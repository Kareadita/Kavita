using System;
using System.Text.RegularExpressions;
using Kavita.Models.Entities.Enums;
using Kavita.Services;

namespace Kavita.Server.Helpers;

/// <summary>
/// Handles all things around Parsing Headers
/// </summary>
public static class BrowserHelper
{
    public static ClientDeviceType DetermineClientType(string userAgent, string? endpoint = null)
    {
        if (string.IsNullOrEmpty(userAgent))
        {
            return ClientDeviceType.Unknown;
        }

        var ua = userAgent.ToLowerInvariant();

        // ua contains "web-app" keyword, it's Kavita web app
        if (ua.Contains("web-app")) return ClientDeviceType.WebApp;
        if (ua.Contains("koreader")) return ClientDeviceType.KoReader;
        // The KOReader sync plugin's user agent is not checked; every sync route is under /api/koreader/
        if (!string.IsNullOrEmpty(endpoint) && endpoint.Contains("/api/koreader/", StringComparison.OrdinalIgnoreCase))
        {
            return ClientDeviceType.KoReader;
        }
        if (ua.Contains("kobo touch")) return ClientDeviceType.Kobo;
        if (ua.Contains("panels")) return ClientDeviceType.Panels;
        if (ua.Contains("librera")) return ClientDeviceType.Librera;
        // Kobo v6 firmware changed the UserAgent to be more generic
        if (ua.Contains("ereader")) return ClientDeviceType.Kobo;
        if (ClientDeviceService.GetToolName(ua) != null) return ClientDeviceType.Tooling;

        // Ensure we test everything else before web browsers, as all UAs will have web browser info
        // If this is an opds url, and it's not a custom server, then return as generic
        if (!string.IsNullOrEmpty(endpoint) && endpoint.Contains("/opds/"))
        {
            return ClientDeviceType.OpdsClient;
        }

        // Web browsers
        if (ua.Contains("chrome") || ua.Contains("firefox") ||
            ua.Contains("safari") || ua.Contains("edge"))
        {
            return ClientDeviceType.WebBrowser;
        }


        return ClientDeviceType.Unknown;
    }

    /// <summary>
    /// Browser name and major version from a plain browser's user agent, or null when none is recognized
    /// </summary>
    public static DetectedBrowser? DetectBrowser(string? userAgent)
    {
        if (string.IsNullOrEmpty(userAgent)) return null;

        // Order matters: Edge and Opera agents also name Chrome, and every Chromium agent names Safari
        return MatchBrowser(userAgent, @"Edg(?:e|A|iOS)?/(\d+)", "Edge")
               ?? MatchBrowser(userAgent, @"OPR/(\d+)", "Opera")
               ?? MatchBrowser(userAgent, @"Firefox/(\d+)", "Firefox")
               ?? MatchBrowser(userAgent, @"FxiOS/(\d+)", "Firefox")
               ?? MatchBrowser(userAgent, @"CriOS/(\d+)", "Chrome")
               ?? MatchBrowser(userAgent, @"Chrome/(\d+)", "Chrome")
               ?? MatchBrowser(userAgent, @"Version/(\d+)[^ ]* (?:Mobile/\S+ )?Safari/", "Safari");
    }

    private static DetectedBrowser? MatchBrowser(string userAgent, string pattern, string name)
    {
        var match = Regex.Match(userAgent, pattern, RegexOptions.None, TimeSpan.FromMilliseconds(100));
        return match.Success ? new DetectedBrowser(name, match.Groups[1].Value) : null;
    }

    public static ClientDevicePlatform DetectPlatform(string userAgent)
    {
        if (string.IsNullOrEmpty(userAgent))
        {
            return ClientDevicePlatform.Unknown;
        }

        var ua = userAgent.ToLowerInvariant();

        if (ua.Contains("windows") || ua.Contains("win32") || ua.Contains("win64"))
            return ClientDevicePlatform.Windows;
        if (ua.Contains("macintosh"))
            return ClientDevicePlatform.MacOs;
        if (ua.Contains("iphone") || ua.Contains("ipad") || ua.Contains("ipod") || ua.Contains("mac os"))
            return ClientDevicePlatform.Ios;

        // Linux and Android are easy to mix-up, we need to use some extra logic
        if (ua.Contains("android"))
            return ClientDevicePlatform.Android;
        if (ua.Contains("linux") && ua.Contains("ubuntu"))
            return ClientDevicePlatform.Linux;
        if (ua.Contains("linux") && !ua.Contains("android"))
            return ClientDevicePlatform.Linux;

        return ClientDevicePlatform.Unknown;
    }

    /// <summary>
    /// Attempts to derive DeviceType based on Platform and ClientType
    /// </summary>
    /// <param name="type"></param>
    /// <param name="platform"></param>
    /// <returns></returns>
    public static string CoaxDeviceType(ClientDeviceType type, ClientDevicePlatform platform)
    {
        return type switch
        {
            ClientDeviceType.KoReader or ClientDeviceType.Panels or ClientDeviceType.Librera =>
                platform is ClientDevicePlatform.Android or ClientDevicePlatform.Ios ? "Mobile" : "Desktop",
            _ => string.Empty
        };
    }

    public sealed record DetectedBrowser(string Name, string MajorVersion);
}
