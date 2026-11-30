using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.User;
using Kavita.Models.Images;
using Kavita.Models.Kobo;

namespace Kavita.Models.Entities.Kobo;
#nullable enable

/// <summary>
/// Records information about a Given Kobo
/// </summary>
public class KoboDeviceProfile
{
    public int Id { get; set; }

    public string Name { get; set; }
    /// <summary>
    /// Null - From Reading Profile
    /// </summary>
    public ReadingDirection? ReadingDirection { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool IsGreyscale { get; set; }
    /// <summary>
    /// Raw string from the header, drives presets
    /// </summary>
    public string KoboModelId { get; set; }

    public string KoboDeviceId { get; set; }
    /// <summary>
    /// Stored as nameof(ImageStep)
    /// </summary>
    public ICollection<string> ImageSteps { get; set; }

    public int AppUserId { get; set; }
    public AppUser AppUser { get; set; }

    public static KoboDeviceProfile Create(KoboRequestHeaders headers, int userId)
    {
        return new KoboDeviceProfile()
        {
            KoboDeviceId = headers.DeviceId,
            KoboModelId = headers.DeviceModel ?? "unknown",
            AppUserId = userId,
        };
    }
}

public enum ReadingDirectionOverride
{
    FromReadingProfile = 0,
    LeftToRight = 1,
    RightToLeft = 2
}
