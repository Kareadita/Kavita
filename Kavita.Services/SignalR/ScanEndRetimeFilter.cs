using System;
using Hangfire;
using Hangfire.Server;
using Kavita.API.Services;
using Kavita.Services.Scanner;
using Microsoft.Extensions.Logging;

namespace Kavita.Services.SignalR;

/// <summary>
/// When a scanner job or a scan request ends, pulls the delayed scan asked for first forward. See <see cref="ITaskScheduler.RetimeDelayedScans"/>
/// </summary>
public class ScanEndRetimeFilter(ILogger<ScanEndRetimeFilter> logger) : IServerFilter
{
    private static readonly TimeSpan RetimeDelay = TimeSpan.FromSeconds(5);
    private static string? _waitingRetimeJobId;

    public void OnPerforming(PerformingContext context)
    {
    }

    public void OnPerformed(PerformedContext context)
    {
        var job = context.BackgroundJob.Job;
        // A request can end without queuing a scan (covered, or its series deleted), and then no scan end would retime
        if (!ScanJobQueue.IsScanOrRequest(job)) return;

        try
        {
            lock (TaskScheduler.ScanRequestLock)
            {
                // Push back rather than skip: a retime that runs before this job leaves Processing sees the scanner busy and does nothing
                if (ScanJobQueue.TryPushBack(_waitingRetimeJobId, nameof(ITaskScheduler.RetimeDelayedScans), RetimeDelay)) return;

                // The ending job is still Processing here, so the retime runs a moment later when it can tell whether the scanner is free
                _waitingRetimeJobId = BackgroundJob.Schedule<ITaskScheduler>(t => t.RetimeDelayedScans(), RetimeDelay);
            }
        }
        catch (Exception ex)
        {
            // An exception thrown here would mark the scan job itself as failed
            logger.LogWarning(ex, "Could not retime delayed scans after {Method} ended", job.Method.Name);
        }
    }
}
