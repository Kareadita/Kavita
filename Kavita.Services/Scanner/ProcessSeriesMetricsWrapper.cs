using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Kavita.API.OpenTelemetry;
using Kavita.API.Services.Scanner;
using Kavita.Models.DTOs.KavitaPlus.Metadata;
using Kavita.Models.Parser;

namespace Kavita.Services.Scanner;

public class ProcessSeriesMetricsWrapper(IScannerMetrics scannerMetrics, ProcessSeries processSeries): IProcessSeries
{
    public async Task<ProcessSeriesResult> ProcessSeriesAsync(MetadataSettingsDto settings, IList<ParserInfo> parsedInfos, ProcessSeriesArgs args)
    {
        var sw = Stopwatch.StartNew();
        ProcessSeriesResult? result = null;
        try
        {
            result = await processSeries.ProcessSeriesAsync(settings, parsedInfos, args);
            return result;
        }
        finally
        {
            scannerMetrics.SeriesFinished(args.Library.Type, result?.SeriesAdded ?? false, sw.Elapsed, result?.Failed ?? true);
        }
    }
}
