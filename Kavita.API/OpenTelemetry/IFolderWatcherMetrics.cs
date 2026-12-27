using System;

namespace Kavita.API.OpenTelemetry;

public enum PollResult
{
    Success,
    Unreachable,
    Failed,
}

public interface IFolderWatcherMetrics
{
    void WatcherError(string action);
    void PollFinished(PollResult result, TimeSpan ran);
}
