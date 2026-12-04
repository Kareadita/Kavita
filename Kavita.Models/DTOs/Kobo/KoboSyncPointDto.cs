using System;
using Kavita.Models.DTOs.Progress;

namespace Kavita.Models.DTOs.Kobo;
#nullable enable

public sealed record KoboSyncPointDto
{
    public int Id { get; set; }
    public string DeviceId { get; set; }
    public ClientDeviceDto? ClientDevice { get; set; }
    /// <summary>
    /// Null until the Kobo syncs on a version that creates profiles
    /// </summary>
    public KoboDeviceProfileDto? Profile { get; set; }
    public int RemovedChapterCount { get; set; }
    public DateTime LastSync { get; set; }
}
