using System.ComponentModel.DataAnnotations;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.User;

namespace Kavita.Models.Entities.Kobo;

/// <summary>
/// Records information about a Given Kobo
/// </summary>
public class KoboDeviceProfile
{
    public int Id { get; set; }

    public string Name { get; set; }
    public ReadingDirectionOverride ReadingDirectionOverride { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool IsGreyscale { get; set; }

    public string KoboDeviceId { get; set; } // unique, indexed
    public int AppUserId { get; set; }
    public AppUser AppUser { get; set; }

    public static KoboDeviceProfile Create(string deviceId, int userId)
    {
        return new KoboDeviceProfile()
        {
            KoboDeviceId = deviceId,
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
