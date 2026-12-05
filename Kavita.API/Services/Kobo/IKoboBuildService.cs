using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.Kobo;

namespace Kavita.API.Services.Kobo;

/// <summary>
/// This is a singleton
/// </summary>
public interface IKoboBuildService
{
    /// <summary>
    /// Builds the kepub at <see cref="KoboBuildRequest.KepubPath"/>. Concurrent calls for the same path share one build.
    /// </summary>
    /// <param name="requestCt">Only stops this caller waiting, the build keeps going for the next request</param>
    Task BuildAsync(KoboBuildRequest request, int userId, LocalizedNamingContext naming, CancellationToken requestCt);
}
