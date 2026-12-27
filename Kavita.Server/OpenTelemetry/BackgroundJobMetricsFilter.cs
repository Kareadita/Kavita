using System;
using System.Diagnostics;
using Hangfire.Common;
using Hangfire.Server;
using Hangfire.States;
using Hangfire.Storage;
using Kavita.API.OpenTelemetry;

namespace Kavita.Server.OpenTelemetry;

public class BackgroundJobMetricsFilter(IBackgroundJobMetrics metrics) : IJobFilter, IServerFilter, IApplyStateFilter
{
    private const string EnqueuedAtParameter = "MetricsEnqueuedAt";
    private const string StartedAtItem = "MetricsStartedAt";

    public bool AllowMultiple => false;
    public int Order => int.MaxValue;

    public void OnStateApplied(ApplyStateContext context, IWriteOnlyTransaction transaction)
    {
        if (context.NewState is not EnqueuedState enqueued) return;

        context.Connection.SetJobParameter(context.BackgroundJob.Id, EnqueuedAtParameter, JobHelper.SerializeDateTime(enqueued.EnqueuedAt));
    }

    public void OnStateUnapplied(ApplyStateContext context, IWriteOnlyTransaction transaction)
    {
    }

    public void OnPerforming(PerformingContext context)
    {
        metrics.JobStarted(GetJobName(context.BackgroundJob.Job), GetTimeWaited(context));
        context.Items[StartedAtItem] = Stopwatch.GetTimestamp();
    }

    public void OnPerformed(PerformedContext context)
    {
        if (!context.Items.TryGetValue(StartedAtItem, out var item) || item is not long startedAt) return;

        metrics.JobFinished(GetJobName(context.BackgroundJob.Job), Stopwatch.GetElapsedTime(startedAt), context.Exception);
    }

    private static TimeSpan GetTimeWaited(PerformingContext context)
    {
        var enqueuedAt = context.Connection.GetJobParameter(context.BackgroundJob.Id, EnqueuedAtParameter);
        if (string.IsNullOrEmpty(enqueuedAt)) return TimeSpan.Zero;

        var waited = DateTime.UtcNow - JobHelper.DeserializeDateTime(enqueuedAt);
        return waited > TimeSpan.Zero ? waited : TimeSpan.Zero;
    }

    private static string GetJobName(Job job)
    {
        var typeName = job.Type.IsInterface && job.Type.Name.StartsWith('I') ? job.Type.Name[1..] : job.Type.Name;
        return $"{typeName}.{job.Method.Name}";
    }
}
