using System;
using Kavita.Common;
using Kavita.Common.EnvironmentInfo;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Serilog;

namespace Kavita.Server.Extensions;

public static class KestrelServerOptionsExtensions
{
    public static void ListenAnyOrIpAddresses(this KestrelServerOptions options, int port, Action<ListenOptions> configure)
    {
        var ipAddresses = Configuration.IpAddresses;
        if (OsInfo.IsDocker || string.IsNullOrEmpty(ipAddresses) || ipAddresses.Equals(Configuration.DefaultIpAddresses))
        {
            options.ListenAnyIP(port, configure);
        }
        else
        {
            foreach (var ipAddress in ipAddresses.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    var address = System.Net.IPAddress.Parse(ipAddress.Trim());
                    options.Listen(address, port, configure);
                }
                catch (Exception ex)
                {
                    Log.Fatal(ex, "Could not parse ip address {IPAddress}", ipAddress);
                }
            }
        }
    }
}
