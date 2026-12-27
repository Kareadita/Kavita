using System;
using System.Threading.Tasks;
using Kavita.Models.Entities.Enums;

namespace Kavita.API.OpenTelemetry;

public enum KoboDownloadResult
{
    Cached,
    Built,
    Original,
}

public interface IKoboMetrics
{
    void BuildStarted(MangaFormat? format, TimeSpan waited);
    Task MeasureBuildAsync(MangaFormat? format, Func<Task> build);
    void FileDownloaded(MangaFormat? format, KoboDownloadResult result);
}
