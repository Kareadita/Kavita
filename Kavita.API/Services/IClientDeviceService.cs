using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.Device.ClientDevice;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.User;

namespace Kavita.API.Services;

public interface IClientDeviceService
{
    Task<ClientDevice> IdentifyOrRegisterDeviceAsync(int userId, ClientInfoData clientInfo, string? uiFingerprint, CancellationToken cancellationToken = default);
    Task<bool> RenameDeviceAsync(int userId, int deviceId, string newName, CancellationToken ct = default);
    Task<bool> DeleteDeviceAsync(int userId, int deviceId, CancellationToken ct = default);
    Task UpdateFriendlyNameAsync(int userId, UpdateClientDeviceNameDto dto, CancellationToken ct = default);
    /// <summary>
    /// Names a Kobo after its model ("Kobo Clara Colour") while it still has its generated name, adding " (2)" when another device of the user already has that name
    /// </summary>
    Task NameKoboAfterModelAsync(int userId, int deviceId, string? model, CancellationToken ct = default);
}
