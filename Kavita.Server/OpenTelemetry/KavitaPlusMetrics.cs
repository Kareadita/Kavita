using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Kavita.API.OpenTelemetry;
using Kavita.Models.Entities.Enums.Audit;
using Kavita.Server.Extensions;

namespace Kavita.Server.OpenTelemetry;

public class KavitaPlusMetrics: IKavitaPlusMetrics
{
    private const string TypeKey = "type";
    private const string StatusKey = "status";

    private readonly Counter<long> _events;

    public KavitaPlusMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(TelemetryExtensions.KavitaMeterName);

        _events = meter.CreateCounter<long>(TelemetryExtensions.KavitaMetricsPrefix + "plus.events",
            description: "Kavita+ events written to the audit log");
    }

    public void EventLogged(KavitaPlusEventType type, AuditStatus status)
    {
        _events.Add(1, new KeyValuePair<string, object?>(TypeKey, type),
            new KeyValuePair<string, object?>(StatusKey, status));
    }
}
