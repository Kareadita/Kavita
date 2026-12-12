using System;
using Kavita.Models.Entities.Interfaces;
using Kavita.Models.Entities.User;

namespace Kavita.Models.Entities.Progress;

/// <summary>
/// Represents the progress a single user has on a given Chapter.
/// </summary>
public class AppUserProgress : IEntityDate
{
    /// <summary>
    /// Id of Entity
    /// </summary>
    public int Id { get; set; }
    /// <summary>
    /// Pages Read for given Chapter
    /// </summary>
    public int PagesRead { get; set; }
    /// <summary>
    /// Volume belonging to Chapter
    /// </summary>
    [Obsolete("No longer guaranteed to be in sync. Use Chapter.VolumeId instead (Chapter moving makes this too complex)")]
    public int VolumeId { get; set; }
    /// <summary>
    /// Series belonging to Chapter
    /// </summary>
    public int SeriesId { get; set; }
    /// <summary>
    /// Library belonging to Chapter
    /// </summary>
    public int LibraryId { get; set; }
    /// <summary>
    /// Chapter
    /// </summary>
    public int ChapterId { get; set; }
    public Chapter Chapter { get; set; }
    /// <summary>
    /// For Book Reader, represents the nearest passed anchor on the screen that can be used to resume scroll point
    /// on next load
    /// </summary>
    public string? BookScrollId { get; set; }
    public string? KoboSpan { get; set; }
    /// <summary>
    /// When this was first created
    /// </summary>
    public DateTime Created { get; set; }
    /// <summary>
    /// Last date this was updated
    /// </summary>
    public DateTime LastModified { get; set; }
    /// <summary>
    /// Total times the underlying Chapter has been fully read
    /// </summary>
    public int TotalReads { get; set; } = 0;

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
    /// <summary>
    /// When the reading this progress comes from actually happened, if that is not when it was saved (reading a client
    /// did offline and reported later). It is cleared by any other change to the progress. <see cref="LastModifiedUtc"/>
    /// stays the time of the save, as syncing to devices relies on that.
    /// </summary>
    public DateTime? LastReadUtc { get; set; }


    // Relationships
    /// <summary>
    /// Navigational Property for EF. Links to a unique AppUser
    /// </summary>
    public AppUser AppUser { get; set; } = null!;
    /// <summary>
    /// User this progress belongs to
    /// </summary>
    public int AppUserId { get; set; }

    public void MarkModified()
    {
        LastModified = DateTime.Now;
        LastModifiedUtc = DateTime.UtcNow;
    }
}
