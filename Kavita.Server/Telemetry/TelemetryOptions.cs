using System;
using System.Collections.Generic;

namespace Kavita.Server.Telemetry;

public sealed class TelemetryOptions
{
    public const string SectionName = "Telemetry";
    public List<TelemetryTarget> Targets { get; init; } = [];
}

public sealed class TelemetryTarget
{
    public Uri? FaroUrl { get; init; }
}
