using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;

namespace Kavita.API.Services;

public interface IExportMetricService
{
    /// <summary>
    /// Takes a fresh metric snapshot, then copies all snapshots into <paramref name="zip"/> under <c>metrics/</c>
    /// </summary>
    Task WriteMetricsAsync(ZipArchive zip, CancellationToken ct = default);
}
