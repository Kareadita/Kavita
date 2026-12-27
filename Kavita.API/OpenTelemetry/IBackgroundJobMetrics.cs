using System;

namespace Kavita.API.OpenTelemetry;

public interface IBackgroundJobMetrics
{
    void JobStarted(string job, TimeSpan waited);
    void JobFinished(string job, TimeSpan ran, Exception? error);
}
