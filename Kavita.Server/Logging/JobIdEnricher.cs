using Kavita.Services.SignalR;
using Serilog.Core;
using Serilog.Events;

namespace Kavita.Server.Logging;

public sealed class JobIdEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        if (JobCorrelation.CurrentCorrelationId is not { } id) return;

        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("CorrelationId", id));
    }
}
