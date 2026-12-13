using System;
using System.Collections.Generic;
using System.Linq;

namespace Kavita.Services.Scanner;

/// <summary>
/// Decides the new run times of delayed scans when a scan or scan request ends. The scan asked for first runs next,
/// the rest wait <see cref="QueuedScanDelay"/> after it. A second job for the same target is dropped and so is a job
/// another one covers, which takes over its place in line
/// </summary>
public static class DelayedScanRetime
{
    public static readonly TimeSpan NextScanDelay = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan QueuedScanDelay = TimeSpan.FromHours(3);

    /// <param name="jobs">Scheduled jobs only, see ScanJobExtensions.Delayed</param>
    public static RetimePlan Plan(IEnumerable<ScanJob> jobs, DateTime nowUtc)
    {
        var byTarget = jobs
            .OrderBy(j => j.CreatedAtUtc)
            .GroupBy(j => new { j.Target, j.Force })
            .ToList();

        var firsts = byTarget.Select(g => g.First()).ToList();
        // A covered request left in line runs first, sees the covering one waiting and skips, so nothing gets pulled forward
        var covered = firsts
#pragma warning disable S2234
            .Where(job => firsts.Exists(other => other.JobId != job.JobId && Covers(other, job)))
#pragma warning restore S2234
            .ToList();

        var deletes = byTarget
            .SelectMany(g => g.Skip(1))
            .Concat(covered)
            .Select(j => j.JobId)
            .ToList();
        var kept = firsts
            .Except(covered)
            .OrderBy(job => firsts.Where(other => Covers(job, other)).Min(other => other.CreatedAtUtc))
            .ToList();
        if (kept.Count == 0) return new RetimePlan([], deletes);

        // A job already due sooner than a minute is left alone, moving it would only make it later
        var nextRunAt = Min(RunAt(kept[0]), nowUtc + NextScanDelay);
        var queuedRunAt = nextRunAt + QueuedScanDelay;

        var moves = kept
            .Select((job, index) => new { job, runAt = index == 0 ? nextRunAt : queuedRunAt })
            .Where(m => RunAt(m.job) != m.runAt)
            .Select(m => new RetimeMove(m.job.JobId, m.runAt))
            .ToList();

        return new RetimePlan(moves, deletes);
    }

    /// <summary>
    /// The rule <see cref="Extensions.ScanJobExtensions.FindWaiting"/> drops a request by
    /// </summary>
    private static bool Covers(ScanJob job, ScanJob other) => job.Target.Covers(other.Target) && (job.Force || !other.Force);

    private static DateTime RunAt(ScanJob job)
    {
        return job.RunAtUtc ?? throw new ArgumentException($"Job {job.JobId} is not scheduled, only delayed jobs can be retimed");
    }

    private static DateTime Min(DateTime a, DateTime b) => a <= b ? a : b;
}
