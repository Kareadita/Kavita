using System.Collections.Generic;
using Kavita.Models.DTOs.MediaErrors;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.DTOs.SignalR.Bodies;

/// <param name="ChaptersUpdated">Existing chapters with a file that changed on disk</param>
/// <param name="ProblemFiles">Every unreadable file in the library, not only ones found this scan</param>
/// <param name="RecentProblemFiles">The most recently seen of <see cref="ProblemFiles"/>, at most <see cref="ScanIssueSummaryDto.MaxIssues"/></param>
/// <param name="EndsJob">No more scan events follow in this job. False for every library but the last in a scan of all libraries</param>
/// <param name="MissingRoots">Library roots that no longer exist. The scan ran without them and removed no series</param>
/// <param name="Outcome">How the scan ended. A series scan always sends <see cref="ScanOutcome.Completed"/>, never the library's</param>
public sealed record LibraryScanEndedEventBodyDto(int LibraryId, string LibraryName,
    int SeriesAdded, int SeriesRemoved, int SeriesFailed,
    int ChaptersAdded, int ChaptersUpdated, int ChaptersRemoved,
    int ProblemFiles, int NewProblemFiles, IList<ScanIssueSummaryItemDto> RecentProblemFiles, bool EndsJob,
    IReadOnlyList<string> MissingRoots, ScanOutcome Outcome);
