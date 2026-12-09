using System;
using System.Collections.Generic;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.Device;
using System.ComponentModel.DataAnnotations;
using Kavita.Models.Attributes;

namespace Kavita.Models.DTOs.Stats.V3;

public sealed record UserStatV3
{
    public AgeRestriction AgeRestriction { get; set; }
    /// <summary>
    /// The last reading progress on the server (in UTC)
    /// </summary>
    public DateTime LastReadTime { get; set; }
    /// <summary>
    /// The last login on the server (in UTC)
    /// </summary>
    public DateTime LastLogin { get; set; }
    /// <summary>
    /// Has the user gone through email confirmation
    /// </summary>
    public bool IsEmailConfirmed { get; set; }
    /// <summary>
    /// Is the Email a valid address
    /// </summary>
    public bool HasValidEmail { get; set; }
    /// <summary>
    /// Float between 0-1 to showcase how much of the libraries a user has access to
    /// </summary>
    public float PercentageOfLibrariesHasAccess { get; set; }
    /// <summary>
    /// Number of reading lists this user created
    /// </summary>
    public int ReadingListsCreatedCount { get; set; }
    /// <summary>
    /// Number of collections this user created
    /// </summary>
    public int CollectionsCreatedCount { get; set; }
    /// <summary>
    /// Number of series in want to read for this user
    /// </summary>
    public int WantToReadSeriesCount { get; set; }
    /// <summary>
    /// Active locale for the user
    /// </summary>
    public string Locale { get; set; }
    /// <summary>
    /// Active Theme (name)
    /// </summary>
    public string ActiveTheme { get; set; }
    /// <summary>
    /// Number of series with Bookmarks created
    /// </summary>
    public int SeriesBookmarksCreatedCount { get; set; }
    /// <summary>
    /// Kavita+ only - Has an AniList Token set
    /// </summary>
    public bool HasAniListToken { get; set; }
    /// <summary>
    /// Kavita+ only - Has a MAL Token set
    /// </summary>
    public bool HasMALToken { get; set; }
    /// <summary>
    /// Number of Smart Filters a user has created
    /// </summary>
    public int SmartFilterCreatedCount { get; set; }
    /// <summary>
    /// Is the user sharing reviews
    /// </summary>
    public bool IsSharingReviews { get; set; }
    /// <summary>
    /// Is the user sharing their profile
    /// </summary>
    public bool IsSharingProfile { get; set; }
    /// <summary>
    /// Is the user sharing annotations
    /// </summary>
    public bool IsSharingAnnotations { get; set; }
    /// <summary>
    /// The number of devices setup and their platforms
    /// </summary>
    [EnumCollection(typeof(EmailDevicePlatform))]
    public ICollection<EmailDevicePlatform> DevicePlatforms { get; set; }
    /// <summary>
    /// Roles for this user
    /// </summary>
    public ICollection<string> Roles { get; set; }
    /// <summary>
    /// Who manages the user (OIDC, Kavita)
    /// </summary>
    [EnumDataType(typeof(IdentityProvider))]
    public IdentityProvider IdentityProvider { get; set; }
    /// <summary>
    /// Total seconds read
    /// </summary>
    /// <remarks>Powers Top Reader badges</remarks>
    public long TotalSecondsRead { get; set; }
    /// <summary>
    /// Total pages read
    /// </summary>
    /// <remarks>Powers Top Reader badges</remarks>
    public long TotalPagesRead { get; set; }
    /// <summary>
    /// Total words read
    /// </summary>
    /// <remarks>Powers Top Reader badges</remarks>
    public long TotalWordsRead { get; set; }
    /// <summary>
    /// An anonymous identifier for the social badges feature. This is the InstallId (which is malleable) and UserId from DB.
    /// </summary>
    public string UserId { get; set; }
    /// <summary>
    /// The user's Kobos, empty when the user has none
    /// </summary>
    public IList<KoboDeviceStatV3> KoboDevices { get; set; }
    /// <summary>
    /// Sync On Deck to the Kobo as a tag. Null for users without a Kobo
    /// </summary>
    public bool? KoboCreateOnDeckCollection { get; set; }
    /// <summary>
    /// Forward unknown requests to the Kobo store. Null for users without a Kobo
    /// </summary>
    public bool? KoboForwardToStore { get; set; }
    /// <summary>
    /// The user's collections per source
    /// </summary>
    public IList<CollectionSourceStatV3> CollectionSources { get; set; }
    /// <summary>
    /// The user's reading lists per provider
    /// </summary>
    public IList<ReadingListProviderStatV3> ReadingListProviders { get; set; }
}