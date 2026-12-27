using Kavita.Models.Entities.Enums.Audit;

namespace Kavita.API.OpenTelemetry;

public interface IKavitaPlusMetrics
{
    void EventLogged(KavitaPlusEventType type, AuditStatus status);
}
