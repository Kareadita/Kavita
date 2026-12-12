using Kavita.Services.Scanner;

namespace Kavita.Services.Tests;

public class DelayedScanRetimeTests
{
    private static readonly DateTime Now = new(2026, 10, 9, 10, 30, 0, DateTimeKind.Utc);

    private static ScanJob Job(string jobId, ScanTarget target, bool force, int createdMinutesAgo, TimeSpan runIn)
    {
        return new ScanJob(jobId, target, force, true, ScanJobState.Scheduled, Now.AddMinutes(-createdMinutesAgo), Now + runIn);
    }

    [Fact]
    public void OldestByCreatedAt_RunsInOneMinute()
    {
        var jobs = new[]
        {
            Job("41", ScanTarget.Library(1), false, 20, TimeSpan.FromHours(1)),
            Job("40", ScanTarget.Library(2), false, 28, TimeSpan.FromHours(2.9)),
            Job("42", ScanTarget.Library(3), false, 10, TimeSpan.FromHours(2)),
        };

        var plan = DelayedScanRetime.Plan(jobs, Now);

        Assert.Equal(Now.AddMinutes(1), plan.Moves.Single(m => m.JobId == "40").RunAtUtc);
        Assert.Empty(plan.Deletes);
    }

    [Fact]
    public void Others_MoveToThreeHoursAfterOldest()
    {
        var jobs = new[]
        {
            Job("40", ScanTarget.Library(2), false, 28, TimeSpan.FromHours(2.5)),
            Job("41", ScanTarget.Library(1), false, 20, TimeSpan.FromHours(2.8)),
            Job("42", ScanTarget.Series(1, 812), true, 5, TimeSpan.FromMinutes(5)),
        };

        var plan = DelayedScanRetime.Plan(jobs, Now);

        var queuedAt = Now.AddMinutes(1).AddHours(3);
        Assert.Equal(queuedAt, plan.Moves.Single(m => m.JobId == "41").RunAtUtc);
        Assert.Equal(queuedAt, plan.Moves.Single(m => m.JobId == "42").RunAtUtc);
    }

    [Fact]
    public void SameTarget_KeepsOldestDeletesRest()
    {
        // A runs, then B, series D and B again are asked for while it does
        var jobs = new[]
        {
            Job("10", ScanTarget.Library(2), false, 30, TimeSpan.FromHours(2.5)),
            Job("11", ScanTarget.Series(1, 812), true, 20, TimeSpan.FromHours(2.7)),
            Job("12", ScanTarget.Library(2), false, 10, TimeSpan.FromHours(2.8)),
        };

        var plan = DelayedScanRetime.Plan(jobs, Now);

        Assert.Equal(["12"], plan.Deletes);
        Assert.Equal(
            [new RetimeMove("10", Now.AddMinutes(1)), new RetimeMove("11", Now.AddMinutes(1).AddHours(3))],
            plan.Moves);
    }

    [Fact]
    public void OldestAlreadyDueSooner_IsNotPushedBack()
    {
        var jobs = new[] { Job("40", ScanTarget.Library(2), false, 28, TimeSpan.FromSeconds(20)) };

        var plan = DelayedScanRetime.Plan(jobs, Now);

        Assert.True(plan.IsEmpty);
    }

    [Fact]
    public void SeriesCoveredByLaterLibraryRequest_IsDeletedAndLibraryRunsFirst()
    {
        var jobs = new[]
        {
            Job("20", ScanTarget.Series(2, 5), false, 30, TimeSpan.FromHours(2.5)),
            Job("21", ScanTarget.Library(2), false, 25, TimeSpan.FromHours(2.6)),
        };

        var plan = DelayedScanRetime.Plan(jobs, Now);

        Assert.Equal(["20"], plan.Deletes);
        Assert.Equal([new RetimeMove("21", Now.AddMinutes(1))], plan.Moves);
    }

    [Fact]
    public void UnforcedCoveredByLaterForcedRequest_IsDeleted()
    {
        var jobs = new[]
        {
            Job("30", ScanTarget.Library(2), false, 30, TimeSpan.FromHours(2.5)),
            Job("31", ScanTarget.Library(2), true, 25, TimeSpan.FromHours(2.6)),
        };

        var plan = DelayedScanRetime.Plan(jobs, Now);

        Assert.Equal(["30"], plan.Deletes);
        Assert.Equal([new RetimeMove("31", Now.AddMinutes(1))], plan.Moves);
    }

    [Fact]
    public void ForcedNotCoveredByUnforced_BothKept()
    {
        var jobs = new[]
        {
            Job("32", ScanTarget.Series(2, 5), true, 30, TimeSpan.FromHours(2.5)),
            Job("33", ScanTarget.Library(2), false, 25, TimeSpan.FromHours(2.6)),
        };

        var plan = DelayedScanRetime.Plan(jobs, Now);

        Assert.Empty(plan.Deletes);
        Assert.Equal(
            [new RetimeMove("32", Now.AddMinutes(1)), new RetimeMove("33", Now.AddMinutes(1).AddHours(3))],
            plan.Moves);
    }

    [Fact]
    public void CoveringRequest_TakesEarliestAskOfWhatItCovers()
    {
        var jobs = new[]
        {
            Job("50", ScanTarget.Series(2, 5), false, 30, TimeSpan.FromHours(2.5)),
            Job("51", ScanTarget.Series(3, 9), false, 28, TimeSpan.FromHours(2.6)),
            Job("52", ScanTarget.Library(2), false, 25, TimeSpan.FromHours(2.7)),
        };

        var plan = DelayedScanRetime.Plan(jobs, Now);

        Assert.Equal(["50"], plan.Deletes);
        Assert.Equal(
            [new RetimeMove("52", Now.AddMinutes(1)), new RetimeMove("51", Now.AddMinutes(1).AddHours(3))],
            plan.Moves.OrderBy(m => m.RunAtUtc));
    }

    [Fact]
    public void NoJobs_EmptyPlan()
    {
        Assert.True(DelayedScanRetime.Plan([], Now).IsEmpty);
    }
}
