using System.ComponentModel.DataAnnotations;

namespace Kavita.Models.DTOs.Device.ClientDevice;

public sealed record UpdateClientDeviceNameDto
{
    [Required]
    public int DeviceId { get; set; }
    /// <summary>
    /// Saved trimmed. Must not match another active device of the user, ignoring case
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string Name { get; set; }
}
