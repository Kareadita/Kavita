using System;
using System.Threading.Tasks;
using Kavita.Database;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Progress;
using Kavita.Server.Helpers;
using Kavita.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.ManualMigrations.v0._9._2;

/// <summary>
/// Reclassifies existing client devices with the v0.9.2 detection (Tooling, KOReader sync, browser names) and recomputes their fingerprint hash
/// </summary>
public class ManualMigrateClientDeviceTypes : ManualMigration
{
    protected override string MigrationName => nameof(ManualMigrateClientDeviceTypes);

    protected override async Task ExecuteAsync(DataContext context, ILogger logger)
    {
        var devices = await context.ClientDevice.ToListAsync();

        var updated = 0;
        foreach (var device in devices)
        {
            var info = device.CurrentClientInfo;
            if (info == null || !NeedsReclassify(info)) continue;

            var generatedName = ClientDeviceService.GenerateFriendlyName(info);
            if (!Reclassify(info)) continue;

            device.DeviceFingerprint = ClientDeviceService.GenerateDeviceFingerprint(info);
            if (device.FriendlyName == generatedName)
            {
                device.FriendlyName = ClientDeviceService.GenerateFriendlyName(info);
            }

            // The JSON column has no value comparer, so an in-place change is not detected
            context.Entry(device).Property(d => d.CurrentClientInfo).IsModified = true;
            updated++;
        }

        await context.SaveChangesAsync();
        logger.LogInformation("Reclassified {Count} of {Total} client devices", updated, devices.Count);
    }

    private static bool NeedsReclassify(ClientInfoData info)
    {
        // Stored rows lack the request path, so a real OPDS reader would lose its type; only tools calling OPDS move
        return info.ClientType is ClientDeviceType.Unknown or ClientDeviceType.WebBrowser
               || (info.ClientType == ClientDeviceType.OpdsClient && ClientDeviceService.GetToolName(info.UserAgent) != null);
    }

    private static bool Reclassify(ClientInfoData info)
    {
        var clientType = BrowserHelper.DetermineClientType(info.UserAgent);

        // Live requests find KOReader sync by its /api/koreader/ path, which stored rows lack; lua-Spore is the agent its sync rows carry
        if (info.UserAgent.Contains("lua-spore", StringComparison.OrdinalIgnoreCase))
        {
            clientType = ClientDeviceType.KoReader;
        }

        var browser = clientType == ClientDeviceType.WebBrowser && string.IsNullOrEmpty(info.Browser)
            ? BrowserHelper.DetectBrowser(info.UserAgent)
            : null;

        if (clientType == info.ClientType && browser == null) return false;

        info.ClientType = clientType;
        info.DeviceType = BrowserHelper.CoaxDeviceType(clientType, info.Platform);
        if (browser != null)
        {
            info.Browser = browser.Name;
            info.BrowserVersion = browser.MajorVersion;
        }

        return true;
    }
}
