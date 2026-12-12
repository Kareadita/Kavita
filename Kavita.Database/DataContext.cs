using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Database;
using Kavita.Database.Extensions;
using Kavita.Models.DTOs.Progress;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.ReadingList;
using Kavita.Models.Entities.Enums.User;
using Kavita.Models.Entities.Enums.UserPreferences;
using Kavita.Models.Entities.History;
using Kavita.Models.Entities.Interfaces;
using Kavita.Models.Entities.Kobo;
using Kavita.Models.Entities.Metadata;
using Kavita.Models.Entities.MetadataMatching;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.ReadingLists;
using Kavita.Models.Entities.Scrobble;
using Kavita.Models.Entities.User;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Kavita.Database;

public sealed class DataContext : IdentityDbContext<AppUser, AppRole, int,
    IdentityUserClaim<int>, AppUserRole, IdentityUserLogin<int>,
    IdentityRoleClaim<int>, IdentityUserToken<int>>, IDataProtectionKeyContext, IDataContext
{
    public DataContext(DbContextOptions options) : base(options)
    {
        ChangeTracker.Tracked += OnEntityTracked;
        ChangeTracker.StateChanged += OnEntityStateChanged;
    }

    public DbSet<Library> Library { get; set; } = null!;
    public DbSet<Series> Series { get; set; } = null!;
    public DbSet<Chapter> Chapter { get; set; } = null!;
    public DbSet<Volume> Volume { get; set; } = null!;
    public DbSet<AppUser> AppUser { get; set; } = null!;
    public DbSet<MangaFile> MangaFile { get; set; } = null!;
    public DbSet<AppUserProgress> AppUserProgresses { get; set; } = null!;
    public DbSet<AppUserRating> AppUserRating { get; set; } = null!;
    public DbSet<ServerSetting> ServerSetting { get; set; } = null!;
    public DbSet<AppUserPreferences> AppUserPreferences { get; set; } = null!;
    public DbSet<SeriesMetadata> SeriesMetadata { get; set; } = null!;
    public DbSet<SeriesMetadataTag> SeriesMetadataTag { get; set; } = null;
    public DbSet<GenreSeriesMetadata> GenreSeriesMetadata { get; set; } = null;
    [Obsolete("Use AppUserCollection")]
    public DbSet<CollectionTag> CollectionTag { get; set; } = null!;
    public DbSet<AppUserBookmark> AppUserBookmark { get; set; } = null!;
    public DbSet<ReadingList> ReadingList { get; set; } = null!;
    public DbSet<ReadingListItem> ReadingListItem { get; set; } = null!;
    public DbSet<Person> Person { get; set; } = null!;
    public DbSet<PersonAlias> PersonAlias { get; set; } = null!;
    public DbSet<Genre> Genre { get; set; } = null!;
    public DbSet<Tag> Tag { get; set; } = null!;
    public DbSet<SiteTheme> SiteTheme { get; set; } = null!;
    public DbSet<SeriesRelation> SeriesRelation { get; set; } = null!;
    public DbSet<FolderPath> FolderPath { get; set; } = null!;
    public DbSet<Device> Device { get; set; } = null!;
    public DbSet<ServerStatistics> ServerStatistics { get; set; } = null!;
    public DbSet<MediaError> MediaError { get; set; } = null!;
    public DbSet<ScrobbleEvent> ScrobbleEvent { get; set; } = null!;
    public DbSet<ScrobbleError> ScrobbleError { get; set; } = null!;
    public DbSet<ScrobbleHold> ScrobbleHold { get; set; } = null!;
    public DbSet<AppUserOnDeckRemoval> AppUserOnDeckRemoval { get; set; } = null!;
    public DbSet<AppUserTableOfContent> AppUserTableOfContent { get; set; } = null!;
    public DbSet<AppUserSmartFilter> AppUserSmartFilter { get; set; } = null!;
    public DbSet<AppUserDashboardStream> AppUserDashboardStream { get; set; } = null!;
    public DbSet<AppUserSideNavStream> AppUserSideNavStream { get; set; } = null!;
    public DbSet<AppUserExternalSource> AppUserExternalSource { get; set; } = null!;
    public DbSet<ExternalReview> ExternalReview { get; set; } = null!;
    public DbSet<ExternalRating> ExternalRating { get; set; } = null!;
    public DbSet<ExternalSeriesMetadata> ExternalSeriesMetadata { get; set; } = null!;
    public DbSet<ExternalRecommendation> ExternalRecommendation { get; set; } = null!;
    public DbSet<ManualMigrationHistory> ManualMigrationHistory { get; set; } = null!;
    [Obsolete("Use IsBlacklisted field on Series")]
    public DbSet<SeriesBlacklist> SeriesBlacklist { get; set; } = null!;
    public DbSet<AppUserCollection> AppUserCollection { get; set; } = null!;
    public DbSet<ChapterPeople> ChapterPeople { get; set; } = null!;
    public DbSet<SeriesMetadataPeople> SeriesMetadataPeople { get; set; } = null!;
    public DbSet<EmailHistory> EmailHistory { get; set; } = null!;
    public DbSet<MetadataSettings> MetadataSettings { get; set; } = null!;
    public DbSet<MetadataFieldMapping> MetadataFieldMapping { get; set; } = null!;
    public DbSet<AppUserChapterRating> AppUserChapterRating { get; set; } = null!;
    public DbSet<AppUserReadingProfile> AppUserReadingProfiles { get; set; } = null!;
    public DbSet<AppUserAnnotation> AppUserAnnotation { get; set; } = null!;
    public DbSet<EpubFont> EpubFont { get; set; } = null!;
    public DbSet<AppUserReadingSession> AppUserReadingSession { get; set; } = null!;
    public DbSet<AppUserReadingSessionActivityData> AppUserReadingSessionActivityData { get; set; } = null!;
    public DbSet<AppUserReadingHistory> AppUserReadingHistory { get; set; } = null!;
    public DbSet<ClientDevice> ClientDevice { get; set; } = null!;
    public DbSet<ClientDeviceHistory> ClientDeviceHistory { get; set; } = null!;
    public DbSet<AppUserAuthKey> AppUserAuthKey { get; set; } = null!;
    public DbSet<KoboSyncPoint> KoboSyncPoints { get; set; } = null!;
    public DbSet<KoboDeviceProfile> KoboDeviceProfile { get; set; } = null!;

    public DbSet<ReadingListTag> ReadingListTag { get; set; } = null!;
    public DbSet<ReadingListRemapRule> ReadingListRemapRule { get; set; } = null!;

    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;

    public DbSet<KavitaPlusAuditLog> KavitaPlusAuditLogs { get; set; } = null!;

    public DbSet<ScrobbleRuleHistory> ScrobbleRuleHistory { get; set; } = null!;
    public DbSet<ImageFile> ImageFile { get; set; } = null!;


    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyJsonColumns();

        builder.Entity<SeriesRelation>()
            .HasOne(pt => pt.Series)
            .WithMany(p => p.Relations)
            .HasForeignKey(pt => pt.SeriesId)
            .OnDelete(DeleteBehavior.Cascade);


        builder.Entity<SeriesRelation>()
            .HasOne(pt => pt.TargetSeries)
            .WithMany(t => t.RelationOf)
            .HasForeignKey(pt => pt.TargetSeriesId)
            .OnDelete(DeleteBehavior.Cascade);



        builder.Entity<ExternalSeriesMetadata>()
            .HasOne(em => em.Series)
            .WithOne(s => s.ExternalSeriesMetadata)
            .HasForeignKey<ExternalSeriesMetadata>(em => em.SeriesId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<AppUserCollection>()
            .Property(b => b.AgeRating)
            .HasDefaultValue(AgeRating.Unknown);

        builder.Entity<MediaError>()
            .HasOne(e => e.Library)
            .WithMany()
            .HasForeignKey(e => e.LibraryId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<MediaError>()
            .HasOne(e => e.Series)
            .WithMany()
            .HasForeignKey(e => e.SeriesId)
            .OnDelete(DeleteBehavior.Cascade);

        #region Reading List
        builder.Entity<ReadingList>()
            .Property(b => b.Provider)
            .HasDefaultValue(ReadingListProvider.None);

        builder.Entity<ReadingListRemapRule>(entity =>
        {
            entity.HasOne(r => r.Series)
                .WithMany()
                .HasForeignKey(r => r.SeriesId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(r => r.Volume)
                .WithMany()
                .HasForeignKey(r => r.VolumeId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(r => r.Chapter)
                .WithMany()
                .HasForeignKey(r => r.ChapterId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(r => r.AppUser)
                .WithMany()
                .HasForeignKey(r => r.AppUserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(r => new { r.NormalizedCblSeriesName, r.IsGlobal, r.AppUserId })
                .HasDatabaseName("IX_ReadingListRemapRule_NormalizedCblSeriesName_IsGlobal_AppUserId");
        });
        #endregion


        #region Library

        builder.Entity<Library>()
            .Property(b => b.AllowScrobbling)
            .HasDefaultValue(true);
        builder.Entity<Library>()
            .Property(b => b.AllowMetadataMatching)
            .HasDefaultValue(true);
        builder.Entity<Library>()
            .Property(b => b.EnableMetadata)
            .HasDefaultValue(true);
        builder.Entity<Library>()
            .Property(l => l.DefaultLanguage)
            .HasDefaultValue(string.Empty);
        builder.Entity<Library>()
            .Property(l => l.ScanInfo)
            .HasJsonConversion(new LibraryScanInfo())
            .HasColumnType("TEXT")
            .IsRequired()
            .HasDefaultValue(new LibraryScanInfo());
        builder.Entity<Library>()
            .Property(l => l.FolderWatchState)
            .HasJsonConversion(new LibraryFolderWatchState())
            .HasColumnType("TEXT")
            .IsRequired()
            .HasDefaultValue(new LibraryFolderWatchState());

        #endregion

        #region Chapter
        builder.Entity<Chapter>()
            .Property(b => b.WebLinks)
            .HasDefaultValue(string.Empty);


        builder.Entity<Chapter>()
            .Property(b => b.ISBN)
            .HasDefaultValue(string.Empty);

        // Configure the many-to-many relationship for Chapter and Person
        builder.Entity<ChapterPeople>()
            .HasKey(cp => new { cp.ChapterId, cp.PersonId, cp.Role });

        builder.Entity<ChapterPeople>()
            .HasOne(cp => cp.Chapter)
            .WithMany(c => c.People)
            .HasForeignKey(cp => cp.ChapterId);

        builder.Entity<ChapterPeople>()
            .HasOne(cp => cp.Person)
            .WithMany(p => p.ChapterPeople)
            .HasForeignKey(cp => cp.PersonId)
            .OnDelete(DeleteBehavior.Cascade);


        builder.Entity<Chapter>()
            .Property(sm => sm.KPlusOverrides)
            .HasJsonConversion([])
            .HasColumnType("TEXT")
            .HasDefaultValue(new List<MetadataSettingField>());

        builder.Entity<Volume>()
            .Property(sm => sm.KPlusOverrides)
            .HasJsonConversion([])
            .HasColumnType("TEXT")
            .HasDefaultValue(new List<MetadataSettingField>());

        builder.Entity<ExternalRating>()
            .HasOne<Chapter>()
            .WithMany(c => c.ExternalRatings)
            .HasForeignKey(e => e.ChapterId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<ExternalReview>()
            .HasOne<Chapter>()
            .WithMany(c => c.ExternalReviews)
            .HasForeignKey(e => e.ChapterId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<ScrobbleEvent>()
            .HasOne(e => e.Chapter)
            .WithMany()
            .HasForeignKey(e => e.ChapterId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<ScrobbleError>()
            .HasOne(e => e.Chapter)
            .WithMany()
            .HasForeignKey(e => e.ChapterId)
            .OnDelete(DeleteBehavior.Cascade);
        #endregion

        #region User & Preferences
        builder.Entity<AppUser>()
            .HasMany(ur => ur.UserRoles)
            .WithOne(u => u.User)
            .HasForeignKey(ur => ur.UserId)
            .IsRequired();

        builder.Entity<AppRole>()
            .HasMany(ur => ur.UserRoles)
            .WithOne(u => u.Role)
            .HasForeignKey(ur => ur.RoleId)
            .IsRequired();

        builder.Entity<AppUserPreferences>()
            .Property(b => b.BookThemeName)
            .HasDefaultValue("Dark");
        builder.Entity<AppUserPreferences>()
            .Property(b => b.BackgroundColor)
            .HasDefaultValue("#000000");
        builder.Entity<AppUserPreferences>()
            .Property(b => b.GlobalPageLayoutMode)
            .HasDefaultValue(PageLayoutMode.Cards);
        builder.Entity<AppUserPreferences>()
            .Property(b => b.BookReaderWritingStyle)
            .HasDefaultValue(WritingStyle.Horizontal);
        builder.Entity<AppUserPreferences>()
            .Property(b => b.Locale)
            .IsRequired(true)
            .HasDefaultValue("en");
        builder.Entity<AppUserPreferences>()
            .Property(b => b.AniListScrobblingEnabled)
            .HasDefaultValue(true);
        builder.Entity<AppUserPreferences>()
            .Property(b => b.WantToReadSync)
            .HasDefaultValue(true);
        builder.Entity<AppUserPreferences>()
            .Property(b => b.AllowAutomaticWebtoonReaderDetection)
            .HasDefaultValue(true);
        builder.Entity<AppUserPreferences>()
            .Property(b => b.ColorScapeEnabled)
            .HasDefaultValue(true);
        builder.Entity<AppUserPreferences>()
            .Property(b => b.PromptForRereadsAfter)
            .HasDefaultValue(30);
        builder.Entity<AppUserPreferences>()
            .Property(b => b.OnDeckProgressDays)
            .HasDefaultValue(30);
        builder.Entity<AppUserPreferences>()
            .Property(b => b.OnDeckUpdateDays)
            .HasDefaultValue(7);

        builder.Entity<AppUserPreferences>()
            .Property(a => a.BookReaderHighlightSlots)
            .HasJsonConversion([])
            .HasColumnType("TEXT")
            .HasDefaultValue(new List<HighlightSlot>());

        builder.Entity<AppUserPreferences>()
            .Property(p => p.CustomKeyBinds)
            .HasJsonConversion([])
            .HasColumnType("TEXT")
            .HasDefaultValue(new Dictionary<KeyBindTarget, IList<KeyBind>>());

        builder.Entity<AppUser>()
            .Property(user => user.IdentityProvider)
            .HasDefaultValue(IdentityProvider.Kavita);

        // EF otherwise writes IdentityUser's backing field and skips AppUser's computed override
        builder.Entity<AppUser>()
            .Property(user => user.NormalizedUserName)
            .UsePropertyAccessMode(PropertyAccessMode.Property);

        builder.Entity<AppUserPreferences>()
            .Property(a => a.SocialPreferences)
            .HasJsonConversion(new AppUserSocialPreferences())
            .HasColumnType("TEXT")
            .HasDefaultValue(new AppUserSocialPreferences());

        builder.Entity<AppUserPreferences>()
            .Property(a => a.OpdsPreferences)
            .HasJsonConversion(new AppUserOpdsPreferences())
            .HasColumnType("TEXT")
            .HasDefaultValue(new AppUserOpdsPreferences());

        builder.Entity<AppUser>()
            .Property(u => u.ScrobbleProviders)
            .HasJsonConversion(new Dictionary<ScrobbleProvider, AppUserScrobbleProvider>())
            .HasColumnType("TEXT")
            .HasDefaultValue(new Dictionary<ScrobbleProvider, AppUserScrobbleProvider>());

        #endregion

        #region AppUserReadingProfile
        builder.Entity<AppUserReadingProfile>()
            .Property(b => b.BookThemeName)
            .HasDefaultValue("Dark");
        builder.Entity<AppUserReadingProfile>()
            .Property(b => b.BackgroundColor)
            .HasDefaultValue("#000000");
        builder.Entity<AppUserReadingProfile>()
            .Property(b => b.BookReaderWritingStyle)
            .HasDefaultValue(WritingStyle.Horizontal);
        builder.Entity<AppUserReadingProfile>()
            .Property(b => b.AllowAutomaticWebtoonReaderDetection)
            .HasDefaultValue(true);

        builder.Entity<AppUserReadingProfile>()
            .PrimitiveCollection(p => p.LibraryIds)
            .HasDefaultValue(new List<int>());
        builder.Entity<AppUserReadingProfile>()
            .PrimitiveCollection(p => p.SeriesIds)
            .HasDefaultValue(new List<int>());
        builder.Entity<AppUserReadingProfile>()
            .PrimitiveCollection(p => p.DeviceIds)
            .HasDefaultValue(new List<int>());
        #endregion

        #region AppUser Streams

        builder.Entity<AppUserDashboardStream>()
            .Property(b => b.StreamType)
            .HasDefaultValue(DashboardStreamType.SmartFilter);
        builder.Entity<AppUserDashboardStream>()
            .HasIndex(e => e.Visible)
            .IsUnique(false);

        builder.Entity<AppUserSideNavStream>()
            .Property(b => b.StreamType)
            .HasDefaultValue(SideNavStreamType.SmartFilter);
        builder.Entity<AppUserSideNavStream>()
            .HasIndex(e => e.Visible)
            .IsUnique(false);

        #endregion

        #region Annoations

        builder.Entity<AppUserAnnotation>()
            .PrimitiveCollection(a => a.Likes)
            .HasDefaultValue(new List<int>());

        #endregion

        #region Reading Sessions & History
        builder.Entity<AppUserReadingSession>()
            .Property(b => b.IsActive)
            .HasDefaultValue(true);

        builder.Entity<AppUserReadingSession>()
            .HasMany(x => x.ActivityData)
            .WithOne(a => a.ReadingSession)
            .HasForeignKey(a => a.AppUserReadingSessionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<AppUserReadingSessionActivityData>(e
            => e.ComplexProperty(d=> d.ClientInfo, b => b.ToJson()));

        builder.Entity<AppUserReadingHistory>()
            .Property(sm => sm.Data)
            .HasJsonConversion(new DailyReadingDataDto())
            .HasColumnType("TEXT")
            .HasDefaultValue(new DailyReadingDataDto());
        builder.Entity<AppUserReadingHistory>()
            .Property(sm => sm.ClientInfoUsed)
            .HasJsonConversion([])
            .HasColumnType("TEXT")
            .HasDefaultValue(new List<ClientInfoData>());

        builder.Entity<AppUserReadingSession>(entity =>
        {
            // Covers: active session lookup, all sessions by user, and cleanup query
            entity.HasIndex(s => new { s.AppUserId, s.IsActive })
                .HasDatabaseName("IX_AppUserReadingSession_AppUserId_IsActive");

            // Cleanup query: finding expired active sessions
            entity.HasIndex(s => new { s.IsActive, s.LastModifiedUtc })
                .HasDatabaseName("IX_AppUserReadingSession_IsActive_LastModifiedUtc");
        });

        builder.Entity<AppUserReadingHistory>(entity =>
        {
            entity.HasIndex(s => new { s.AppUserId, s.DateUtc})
                .HasDatabaseName("IX_AppUserReadingHistory_AppUserId_DateUtc");
        });

        #endregion

        #region Client Device
        builder.Entity<ClientDevice>()
            .Property(sm => sm.CurrentClientInfo)
            .HasJsonConversion(new ClientInfoData())
            .HasColumnType("TEXT")
            .HasDefaultValue(new ClientInfoData());

        builder.Entity<ClientDeviceHistory>()
            .Property(sm => sm.ClientInfo)
            .HasJsonConversion(new ClientInfoData())
            .HasColumnType("TEXT")
            .HasDefaultValue(new ClientInfoData());
        #endregion

        #region SeriesMetadata

        builder.Entity<SeriesMetadata>()
            .HasMany(sm => sm.Tags)
            .WithMany(t => t.SeriesMetadatas)
            .UsingEntity<SeriesMetadataTag>();

        builder.Entity<SeriesMetadata>()
            .HasMany(sm => sm.Genres)
            .WithMany(t => t.SeriesMetadatas)
            .UsingEntity<GenreSeriesMetadata>();

        builder.Entity<SeriesMetadata>()
            .Property(sm => sm.KPlusOverrides)
            .HasJsonConversion([])
            .HasColumnType("TEXT")
            .HasDefaultValue(new List<MetadataSettingField>());

        builder.Entity<SeriesMetadataPeople>()
            .HasKey(smp => new { smp.SeriesMetadataId, smp.PersonId, smp.Role });

        builder.Entity<SeriesMetadataPeople>()
            .HasOne(smp => smp.SeriesMetadata)
            .WithMany(sm => sm.People)
            .HasForeignKey(smp => smp.SeriesMetadataId);

        builder.Entity<SeriesMetadataPeople>()
            .HasOne(smp => smp.Person)
            .WithMany(p => p.SeriesMetadataPeople)
            .HasForeignKey(smp => smp.PersonId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<SeriesMetadataPeople>()
            .Property(b => b.OrderWeight)
            .HasDefaultValue(0);

        builder.Entity<MetadataSettings>()
            .Property(x => x.AgeRatingMappings)
            .HasJsonConversion([]);

        builder.Entity<MetadataSettings>()
            .Property(x => x.ExternalAgeRatingMappings)
            .HasJsonConversion([]);

        builder.Entity<SeriesMetadata>()
            .Property(b => b.WebLinks)
            .HasDefaultValue(string.Empty);

        // Ensure blacklist is stored as a JSON array
        builder.Entity<MetadataSettings>()
            .Property(x => x.Blacklist)
            .HasJsonConversion([]);
        builder.Entity<MetadataSettings>()
            .Property(x => x.Whitelist)
            .HasJsonConversion([]);
        builder.Entity<MetadataSettings>()
            .Property(x => x.Overrides)
            .HasJsonConversion([]);

        builder.Entity<MetadataSettings>()
            .Property(x => x.LibraryLanguageTitleOverrides)
            .HasJsonConversion(new Dictionary<int, SeriesNameLanguage>())
            .HasColumnType("TEXT")
            .HasDefaultValue(new Dictionary<int, SeriesNameLanguage>());

        // Defaults must match the property initializers on MetadataSettings, else existing installs (which take
        // the column default) and fresh installs (which take the initializer) would ship different behaviour
        builder.Entity<MetadataSettings>()
            .Property(b => b.GlobalNameLanguages)
            .HasDefaultValue("en");
        builder.Entity<MetadataSettings>()
            .Property(b => b.GlobalLocalizedNameLanguages)
            .HasDefaultValue("ja-Latn");

        // Configure one-to-many relationship
        builder.Entity<MetadataSettings>()
            .HasMany(x => x.FieldMappings)
            .WithOne(x => x.MetadataSettings)
            .HasForeignKey(x => x.MetadataSettingsId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<MetadataSettings>()
            .Property(b => b.Enabled)
            .HasDefaultValue(true);
        builder.Entity<MetadataSettings>()
            .Property(b => b.EnableCoverImage)
            .HasDefaultValue(true);
        builder.Entity<MetadataSettings>()
            .Property(b => b.EnableAgeRating)
            .HasDefaultValue(true);

        #endregion

        #region AppUserAuthKey
        builder.Entity<AppUserAuthKey>()
            .Property(a => a.Provider)
            .HasDefaultValue(AuthKeyProvider.User);
        #endregion

        #region AppUserBookmark
        builder.Entity<AppUserBookmark>(entity =>
        {
            entity.HasOne(b => b.Series)
                .WithMany()
                .HasForeignKey(b => b.SeriesId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(b => b.Volume)
                .WithMany()
                .HasForeignKey(b => b.VolumeId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(b => b.Chapter)
                .WithMany()
                .HasForeignKey(b => b.ChapterId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(b => b.AppUser)
                .WithMany(u => u.Bookmarks)
                .HasForeignKey(b => b.AppUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        #endregion

        #region Image Files
        builder.Entity<ImageFile>(entity =>
        {
            entity.HasIndex(f => new { f.FileName, f.Kind })
                .IsUnique()
                .HasDatabaseName("IX_ImageFile_FileName_Kind");
            entity.HasIndex(f => new { f.Kind, f.Key })
                .HasDatabaseName("IX_ImageFile_Kind_Key");
        });

        builder.Entity<Chapter>().HasOne(e => e.CoverImageFile).WithMany()
            .HasForeignKey(e => e.CoverImageFileId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.Entity<Volume>().HasOne(e => e.CoverImageFile).WithMany()
            .HasForeignKey(e => e.CoverImageFileId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.Entity<Series>().HasOne(e => e.CoverImageFile).WithMany()
            .HasForeignKey(e => e.CoverImageFileId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.Entity<Library>().HasOne(e => e.CoverImageFile).WithMany()
            .HasForeignKey(e => e.CoverImageFileId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<Person>().HasOne(e => e.CoverImageFile).WithMany()
            .HasForeignKey(e => e.CoverImageFileId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<ReadingList>().HasOne(e => e.CoverImageFile).WithMany()
            .HasForeignKey(e => e.CoverImageFileId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<AppUser>().HasOne(e => e.CoverImageFile).WithMany()
            .HasForeignKey(e => e.CoverImageFileId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<AppUserCollection>().HasOne(e => e.CoverImageFile).WithMany()
            .HasForeignKey(e => e.CoverImageFileId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<AppUserBookmark>().HasOne(e => e.ImageFile).WithMany()
            .HasForeignKey(e => e.ImageFileId).OnDelete(DeleteBehavior.SetNull);
        #endregion

        #region Search Indexes
        // Series indexes for search
        builder.Entity<Series>(entity =>
        {
            entity.HasIndex(s => new { s.LibraryId, s.Format, s.NormalizedName })
                .HasDatabaseName("IX_Series_LibraryId_Format_NormalizedName");

            entity.HasIndex(s => new { s.LibraryId, s.Format, s.NormalizedLocalizedName })
                .HasDatabaseName("IX_Series_LibraryId_Format_NormalizedLocalizedName");

            entity.HasIndex(s => new { s.LibraryId, s.Format, s.NormalizedOriginalName })
                .HasDatabaseName("IX_Series_LibraryId_Format_NormalizedOriginalName");

            entity.HasIndex(s => s.LibraryId)
                .HasDatabaseName("IX_Series_LibraryId");
        });

        builder.Entity<SeriesMetadata>(entity =>
        {
            entity.HasIndex(sm => sm.AgeRating)
                .HasDatabaseName("IX_SeriesMetadata_AgeRating");

            // This composite helps age-restricted queries
            entity.HasIndex(sm => new { sm.SeriesId, sm.AgeRating })
                .HasDatabaseName("IX_SeriesMetadata_SeriesId_AgeRating");
        });

        // Chapter indexes
        builder.Entity<Chapter>(entity =>
        {
            entity.HasIndex(c => c.TitleName)
                .HasDatabaseName("IX_Chapter_TitleName");
        });

        // MangaFile indexes (admin search)
        builder.Entity<MangaFile>(entity =>
        {
            entity.HasIndex(f => f.FilePath)
                .HasDatabaseName("IX_MangaFile_FilePath");
        });

        // AppUserBookmark composite for user lookups
        builder.Entity<AppUserBookmark>(entity =>
        {
            entity.HasIndex(b => new { b.AppUserId, b.SeriesId })
                .HasDatabaseName("IX_AppUserBookmark_AppUserId_SeriesId");
        });

        // Cover the date range + library filter on ActivityData
        builder.Entity<AppUserReadingSessionActivityData>()
            .HasIndex(a => new { a.StartTimeUtc, a.LibraryId })
            .HasDatabaseName("IX_ActivityData_StartTimeUtc_LibraryId");

        builder.Entity<KavitaPlusAuditLog>(entity =>
        {
            entity.HasIndex(e => new { e.Category, e.CreatedUtc })
                .HasDatabaseName("IX_KavitaPlusAuditLog_Category_CreatedUtc");
            entity.HasIndex(e => new { e.SeriesId, e.CreatedUtc })
                .HasDatabaseName("IX_KavitaPlusAuditLog_SeriesId_CreatedUtc");
            entity.HasIndex(e => new { e.SubjectType, e.SubjectId })
                .HasDatabaseName("IX_KavitaPlusAuditLog_SubjectType_SubjectId");
            entity.HasIndex(e => e.CreatedUtc)
                .HasDatabaseName("IX_KavitaPlusAuditLog_CreatedUtc");
            entity.HasIndex(e => e.UserId)
                .HasDatabaseName("IX_KavitaPlusAuditLog_UserId");
            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.ScrobbleError)
                .WithMany()
                .HasForeignKey(e => e.ScrobbleErrorId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<KoboDeviceProfile>(entity =>
        {
            entity.ComplexProperty(e => e.ImageSteps);

            entity.HasIndex(e => new { e.AppUserId, e.KoboDeviceId })
                .IsUnique()
                .HasDatabaseName("IX_KoboDeviceProfile_AppUserId_KoboDeviceId");

            entity.HasOne(e => e.AppUser)
                .WithMany(u => u.KoboDeviceProfiles)
                .HasForeignKey(e => e.AppUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ScrobbleRuleHistory>(entity =>
        {
            // One delivered row per (user, provider, rule, series, chapter). ChapterId is null for series-based providers.
            entity.HasIndex(e => new { e.AppUserId, e.Provider, e.RuleKind, e.SeriesId, e.ChapterId })
                .IsUnique()
                .HasDatabaseName("IX_ScrobbleRuleHistory_User_Provider_Rule_Series_Chapter");
            // Reset/purge lookups by user + series
            entity.HasIndex(e => new { e.AppUserId, e.SeriesId })
                .HasDatabaseName("IX_ScrobbleRuleHistory_AppUserId_SeriesId");

            entity.HasOne(e => e.AppUser)
                .WithMany()
                .HasForeignKey(e => e.AppUserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Series)
                .WithMany()
                .HasForeignKey(e => e.SeriesId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Chapter)
                .WithMany()
                .HasForeignKey(e => e.ChapterId)
                .OnDelete(DeleteBehavior.Cascade);
            // The event is reaped ~7 days after processing while this row must outlive it.
            entity.HasOne(e => e.ScrobbleEvent)
                .WithMany()
                .HasForeignKey(e => e.ScrobbleEventId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        #endregion
    }

    #nullable enable
    private static void OnEntityTracked(object? sender, EntityTrackedEventArgs e)
    {
        if (e.FromQuery || e.Entry.State != EntityState.Added || e.Entry.Entity is not IEntityDate entity) return;

        entity.LastModified = DateTime.Now;
        entity.LastModifiedUtc = DateTime.UtcNow;

        // This allows for mocking
        if (entity.Created == DateTime.MinValue)
        {
            entity.Created = DateTime.Now;
            entity.CreatedUtc = DateTime.UtcNow;
        }
    }

    private static void OnEntityStateChanged(object? sender, EntityStateChangedEventArgs e)
    {
        if (e.NewState != EntityState.Modified || e.Entry.Entity is not IEntityDate entity) return;
        entity.LastModified = DateTime.Now;
        entity.LastModifiedUtc = DateTime.UtcNow;

        // A time the reading really happened only describes the progress as it was saved with it
        if (e.Entry.Entity is AppUserProgress progress && !e.Entry.Property(nameof(AppUserProgress.LastReadUtc)).IsModified)
        {
            progress.LastReadUtc = null;
        }
    }
    #nullable disable

    private void OnSaveChanges()
    {
        foreach (var saveEntity in ChangeTracker.Entries()
                     .Where(e => e.State == EntityState.Modified)
                     .Select(entry => entry.Entity)
                     .OfType<IHasConcurrencyToken>())
        {
            saveEntity.OnSavingChanges();
        }
    }

    #region SaveChanges overrides

    public override int SaveChanges()
    {
        OnSaveChanges();

        return base.SaveChanges();
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        OnSaveChanges();

        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default(CancellationToken))
    {
        OnSaveChanges();

        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default(CancellationToken))
    {
        OnSaveChanges();

        return base.SaveChangesAsync(cancellationToken);
    }

    #endregion
}
