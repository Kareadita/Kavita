using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HtmlAgilityPack;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.API.Services.SignalR;
using Kavita.Common;
using Kavita.Common.EnvironmentInfo;
using Kavita.Common.Helpers;
using Kavita.Common.Extensions;
using Kavita.Models.DTOs.SignalR;
using Kavita.Models.DTOs.Theme;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums.Theme;
using Kavita.Models.Misc;
using Kavita.Services.Extensions;
using Kavita.Services.Scanner;
using Markdig;
using Microsoft.Extensions.Logging;
using Markdown = Markdig.Markdown;

namespace Kavita.Services;

/// <summary>
/// The readme of the Theme repo
/// </summary>
internal class ThemeMetadata
{
    public string Author { get; set; }
    public string AuthorUrl { get; set; }
    public string Description { get; set; }
    public Version LastCompatible { get; set; }
}

public class ThemeService(
    IDirectoryService directoryService,
    IUnitOfWork unitOfWork,
    IEventHub eventHub,
    ILogger<ThemeService> logger,
    IGithubApiService githubApiService)
    : IThemeService
{
    private readonly MarkdownPipeline _markdownPipeline = new MarkdownPipelineBuilder().UseGithub().Build();

    private const string ThemesRepo = "Kareadita/Themes";
    private const string Branch = "main";
    private const string NativeThemesFolder = "Native Themes";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromHours(4);
    private const long MaxThemeFileSize = 2 * 1024 * 1024; // 2MB (Elegant is ~100KB)

    /// <summary>
    /// Given a themeId, return the content inside that file
    /// </summary>
    /// <param name="themeId"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    public async Task<string> GetContent(int themeId, CancellationToken ct = default)
    {
        var theme = await unitOfWork.SiteThemeRepository.GetThemeDto(themeId) ?? throw new KavitaException("theme-doesnt-exist");
        var themeFile = directoryService.FileSystem.Path.Join(directoryService.SiteThemeDirectory, theme.FileName);
        if (string.IsNullOrEmpty(themeFile) || !directoryService.FileSystem.File.Exists(themeFile))
            throw new KavitaException("theme-doesnt-exist");

        return await directoryService.FileSystem.File.ReadAllTextAsync(themeFile, ct);
    }

    public async Task<List<DownloadableSiteThemeDto>> GetDownloadableThemes(CancellationToken ct = default)
    {
        // Avoid a duplicate Dark issue some users faced during migration
        var existingThemes = (await unitOfWork.SiteThemeRepository.GetThemeDtos())
            .GroupBy(k => k.Name)
            .ToDictionary(g => g.Key, g => g.First());

        var tree = await githubApiService.GetTreeAsync(ThemesRepo, Branch, CacheTtl, ct);
        if (!tree.HasValue) throw new KavitaException("github-unavailable");

        var themeDirectories = tree.Value.GetChildren(NativeThemesFolder).Where(e => e.IsFolder).ToList();

        var themeMetadata = await GetReadme(ct);

        var themeDtos = new List<DownloadableSiteThemeDto>();
        foreach (var themeDir in themeDirectories)
        {
            var themeName = themeDir.Name.Trim();
            var themeContents = GetFiles(tree.Value, themeDir.Path);

            var cssFile = themeContents.FirstOrDefault(c => c.Name.EndsWith(".css"));
            if (cssFile == null) continue;

            var dto = new DownloadableSiteThemeDto()
            {
                Name = themeName,
                CssUrl = GetRawUrl(cssFile),
                CssFile = cssFile.Name,
                PreviewUrls = GetPreviewUrls(themeContents),
                Sha = cssFile.Sha,
                Path = themeDir.Path,
                AlreadyDownloaded = existingThemes.ContainsKey(themeName),
            };

            if (themeMetadata.TryGetValue(themeName, out var metadata))
            {
                dto.Author = metadata.Author;
                dto.LastCompatibleVersion = metadata.LastCompatible.ToString();
                dto.IsCompatible = BuildInfo.Version <= metadata.LastCompatible;
                dto.Description = metadata.Description;
            }

            themeDtos.Add(dto);
        }

        return themeDtos;
    }

    private List<string> GetPreviewUrls(IEnumerable<GithubTree.Entry> themeContents)
    {
        return themeContents
            .Where(c => Parser.IsImage(c.Name))
            .Select(GetRawUrl)
            .ToList();
    }

    private static List<GithubTree.Entry> GetFiles(GithubTree tree, string folderPath)
    {
        return tree.GetChildren(folderPath).Where(e => e.IsFile).ToList();
    }

    private string GetRawUrl(GithubTree.Entry entry)
    {
        return githubApiService.GetRawUrl(ThemesRepo, Branch, entry.Path);
    }

    /// <summary>
    /// Returns a map of all Native Themes names mapped to their metadata
    /// </summary>
    /// <returns></returns>
    private async Task<IDictionary<string, ThemeMetadata>> GetReadme(CancellationToken ct = default)
    {
        var themes = new Dictionary<string, ThemeMetadata>();

        var readme = await githubApiService.DownloadRawAsync(ThemesRepo, Branch, "README.md", CacheTtl, ct);
        if (!readme.HasValue) return themes;

        var htmlContent  = Markdown.ToHtml(readme.Value, _markdownPipeline);
        var htmlDoc = new HtmlDocument();
        htmlDoc.LoadHtml(htmlContent);

        var table = htmlDoc.DocumentNode.SelectSingleNode("//h2[text()='Native Themes']/following-sibling::table[1]");

        if (table == null) return themes;

        var rows = table.SelectNodes(".//tbody/tr");

        foreach (var row in rows)
        {
            var cells = row.SelectNodes("td");

            if (cells is not { Count: >= 4 } || string.IsNullOrWhiteSpace(cells[0].InnerText)) continue;

            var themeName = cells[0].InnerText.Trim();

            var themeMetadata = new ThemeMetadata
            {
                Author = System.Net.WebUtility.HtmlDecode(cells[1].InnerText.Trim()),
                Description = System.Net.WebUtility.HtmlDecode(cells[2].InnerText.Trim()),
                LastCompatible = Version.TryParse(cells[3].InnerText.Trim(), out var v) ? v : new Version(0, 0)
            };

            themes.TryAdd(themeName, themeMetadata);
        }

        return themes;
    }


    private async Task<string?> DownloadThemeFile(GithubTree.Entry cssFile, CancellationToken ct)
    {
        var fileName = directoryService.FileSystem.Path.GetFileName(cssFile.Name);
        if (string.IsNullOrEmpty(fileName) || !fileName.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Refusing to download theme file {Path}, not a css file", cssFile.Path);
            return null;
        }

        if (cssFile.Size > MaxThemeFileSize)
        {
            logger.LogWarning("Refusing to download theme file {Path}, {Size} bytes exceeds the {Max} byte limit",
                cssFile.Path, cssFile.Size, MaxThemeFileSize);
            return null;
        }

        var content = await githubApiService.DownloadRawAsync(ThemesRepo, Branch, cssFile.Path, ct: ct);
        if (!content.HasValue || content.Value.Length > MaxThemeFileSize) return null;

        directoryService.ExistOrCreate(directoryService.SiteThemeDirectory);
        var finalLocation = directoryService.FileSystem.Path.Join(directoryService.SiteThemeDirectory, fileName);
        await directoryService.FileSystem.File.WriteAllTextAsync(finalLocation, content.Value, ct);

        return fileName;
    }


    public async Task<SiteTheme> DownloadRepoTheme(string themeName, CancellationToken ct = default)
    {
        themeName = themeName.Trim();
        if (string.IsNullOrEmpty(themeName))
        {
            throw new KavitaException("theme-doesnt-exist");
        }

        var downloadable = (await GetDownloadableThemes(ct))
                           .FirstOrDefault(t => t.Name.Equals(themeName, StringComparison.OrdinalIgnoreCase));
        if (downloadable == null)
        {
            throw new KavitaException("theme-doesnt-exist");
        }

        var tree = await githubApiService.GetTreeAsync(ThemesRepo, Branch, CacheTtl, ct);
        if (!tree.HasValue) throw new KavitaException("github-unavailable");

        var cssFile = tree.Value.Find($"{downloadable.Path}/{downloadable.CssFile}") ?? throw new KavitaException("theme-doesnt-exist");

        var existingThemes = await unitOfWork.SiteThemeRepository.GetThemes();
        if (existingThemes.Any(t => t.NormalizedName == downloadable.Name.ToNormalized() ||
                                    string.Equals(t.FileName, cssFile.Name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new KavitaException("theme-already-exists");
        }

        var fileName = await DownloadThemeFile(cssFile, ct) ?? throw new KavitaException("theme-download-failed");

        // Create a new entry and note that this is downloaded
        var theme = new SiteTheme()
        {
            Name = downloadable.Name,
            NormalizedName = downloadable.Name.ToNormalized(),
            FileName = fileName,
            Provider = ThemeProvider.Custom,
            IsDefault = false,
            GitHubPath = downloadable.Path,
            Description = downloadable.Description,
            PreviewUrls = string.Join('|', downloadable.PreviewUrls),
            Author = downloadable.Author,
            ShaHash = cssFile.Sha,
            CompatibleVersion = downloadable.LastCompatibleVersion,
        };
        unitOfWork.SiteThemeRepository.Add(theme);

        await unitOfWork.CommitAsync(ct);

        // Inform about the new theme
        await eventHub.SendMessageAsync(MessageFactory.NotificationProgress,
            MessageFactory.SiteThemeProgressEvent(directoryService.FileSystem.Path.GetFileName(theme.FileName), theme.Name,
                ProgressEventType.Ended), ct: ct);

        return theme;
    }

    public async Task SyncThemes(CancellationToken ct = default)
    {
        var tree = await githubApiService.GetTreeAsync(ThemesRepo, Branch, CacheTtl, ct);
        if (!tree.HasValue)
        {
            logger.LogWarning("Skipping Sync Themes, GitHub is unavailable");
            return;
        }

        var themes = await unitOfWork.SiteThemeRepository.GetThemes();
        var themeMetadata = await GetReadme(ct);
        foreach (var theme in themes)
        {
            await SyncTheme(theme, tree.Value, themeMetadata, ct);
        }
        logger.LogInformation("Sync Themes complete");
    }

    /// <summary>
    /// If the Theme is from the Theme repo, see if there is a new version that is compatible
    /// </summary>
    /// <param name="theme"></param>
    /// <param name="tree">The Theme repo tree</param>
    /// <param name="themeMetadata">The Readme information</param>
    /// <param name="ct"></param>
    private async Task SyncTheme(SiteTheme? theme, GithubTree tree, IDictionary<string, ThemeMetadata> themeMetadata,
        CancellationToken ct = default)
    {
        // Given a theme, first validate that it is applicable
        if (theme == null || theme.Provider == ThemeProvider.System || string.IsNullOrEmpty(theme.GitHubPath))
        {
            logger.LogInformation("Cannot Sync {ThemeName} as it is not valid", theme?.Name);
            return;
        }

        if (new Version(theme.CompatibleVersion) > BuildInfo.Version)
        {
            logger.LogDebug("{ThemeName} theme supports a more up-to-date version ({Version}) of Kavita. Please update", theme.Name, theme.CompatibleVersion);
            return;
        }


        var themeContents = GetFiles(tree, theme.GitHubPath);
        var cssFile = themeContents.FirstOrDefault(c => c.Name.EndsWith(".css"));

        if (cssFile == null) return;

        // Update any metadata
        if (themeMetadata.TryGetValue(theme.Name, out var metadata))
        {
            theme.Description = metadata.Description;
            theme.Author = metadata.Author;
            theme.CompatibleVersion = metadata.LastCompatible.ToString();
            theme.PreviewUrls = string.Join('|', GetPreviewUrls(themeContents));
        }

        var hasUpdated = cssFile.Sha != theme.ShaHash;
        if (hasUpdated)
        {
            logger.LogDebug("Theme {ThemeName} is out of date, updating", theme.Name);

            var fileName = await DownloadThemeFile(cssFile, ct);
            if (fileName != null)
            {
                theme.FileName = fileName;
                theme.ShaHash = cssFile.Sha;
                logger.LogInformation("Updated Theme on disk for {ThemeName}", theme.Name);
            }
        }

        await unitOfWork.CommitAsync();


        if (hasUpdated)
        {
            await eventHub.SendMessageAsync(MessageFactory.SiteThemeUpdated,
                MessageFactory.SiteThemeUpdatedEvent(theme.Name));
        }

        // Send an update to refresh metadata around the themes
        await eventHub.SendMessageAsync(MessageFactory.NotificationProgress,
            MessageFactory.SiteThemeProgressEvent(directoryService.FileSystem.Path.GetFileName(theme.FileName), theme.Name,
                ProgressEventType.Ended));

        logger.LogInformation("Theme Sync complete");
    }

    /// <summary>
    /// Deletes a SiteTheme. The CSS file will be moved to temp/ to allow user to recover data
    /// </summary>
    /// <param name="siteThemeId"></param>
    /// <param name="ct"></param>
    public async Task DeleteTheme(int siteThemeId, CancellationToken ct = default)
    {
        // Validate no one else is using this theme
        var inUse = await unitOfWork.SiteThemeRepository.IsThemeInUse(siteThemeId);
        if (inUse)
        {
            throw new KavitaException("errors.delete-theme-in-use");
        }

        var siteTheme = await unitOfWork.SiteThemeRepository.GetTheme(siteThemeId);
        if (siteTheme == null) return;

        await RemoveTheme(siteTheme);
    }

    /// <summary>
    /// This assumes a file is already in temp directory and will be used for
    /// </summary>
    /// <param name="tempFile"></param>
    /// <param name="username"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    public async Task<SiteTheme> CreateThemeFromFile(string tempFile, string username, CancellationToken ct = default)
    {
        if (!directoryService.FileSystem.File.Exists(tempFile))
        {
            logger.LogInformation("Unable to create theme from manual upload as file not in temp");
            throw new KavitaException("errors.theme-manual-upload");
        }


        var filename = directoryService.FileSystem.FileInfo.New(tempFile).Name;
        var themeName = Path.GetFileNameWithoutExtension(filename);

        if (await unitOfWork.SiteThemeRepository.GetThemeDtoByName(themeName) != null)
        {
            throw new KavitaException("errors.theme-already-in-use");
        }

        directoryService.CopyFileToDirectory(tempFile, directoryService.SiteThemeDirectory);
        var finalLocation = directoryService.FileSystem.Path.Join(directoryService.SiteThemeDirectory, filename);


        // Create a new entry and note that this is downloaded
        var theme = new SiteTheme()
        {
            Name = Path.GetFileNameWithoutExtension(filename),
            NormalizedName = themeName.ToNormalized(),
            FileName = directoryService.FileSystem.Path.GetFileName(finalLocation),
            Provider = ThemeProvider.Custom,
            IsDefault = false,
            Description = $"Manually uploaded via UI by {username}",
            PreviewUrls = string.Empty,
            Author = username,
        };
        unitOfWork.SiteThemeRepository.Add(theme);

        await unitOfWork.CommitAsync(ct);

        // Inform about the new theme
        await eventHub.SendMessageAsync(MessageFactory.NotificationProgress,
            MessageFactory.SiteThemeProgressEvent(directoryService.FileSystem.Path.GetFileName(theme.FileName), theme.Name,
                ProgressEventType.Ended), ct: ct);
        return theme;

    }


    /// <summary>
    /// Removes the theme and any references to it from Pref and sets them to the default at the time.
    /// This commits to DB.
    /// </summary>
    /// <param name="theme"></param>
    private async Task RemoveTheme(SiteTheme theme)
    {
        logger.LogInformation("Removing {ThemeName}. File can be found in temp/ until nightly cleanup", theme.Name);
        var prefs = await unitOfWork.UserRepository.GetAllPreferencesByThemeAsync(theme.Id);
        var defaultTheme = await unitOfWork.SiteThemeRepository.GetDefaultTheme();
        foreach (var pref in prefs)
        {
            pref.Theme = defaultTheme;
            unitOfWork.UserRepository.Update(pref);
        }

        try
        {
            // Copy the theme file to temp for nightly removal (to give user time to reclaim if made a mistake)
            var existingLocation =
                directoryService.FileSystem.Path.Join(directoryService.SiteThemeDirectory, theme.FileName);
            var newLocation =
                directoryService.FileSystem.Path.Join(directoryService.TempDirectory, theme.FileName);

            if (!directoryService.FileSystem.File.Exists(newLocation))
            {
                logger.LogInformation("Copying Deleted theme file ({FileName}) to config/temp, it will be removed at midnight", theme.FileName);
                directoryService.CopyFileToDirectory(existingLocation, directoryService.TempDirectory);
            }

            directoryService.DeleteFiles([existingLocation]);
        }
        catch (Exception) { /* Swallow */ }


        unitOfWork.SiteThemeRepository.Remove(theme);
        await unitOfWork.CommitAsync();
    }

    /// <summary>
    /// Updates the themeId to the default theme, all others are marked as non-default
    /// </summary>
    /// <param name="themeId"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    /// <exception cref="KavitaException">If theme does not exist</exception>
    public async Task UpdateDefault(int themeId, CancellationToken ct = default)
    {
        try
        {
            var theme = await unitOfWork.SiteThemeRepository.GetThemeDto(themeId);
            if (theme == null) throw new KavitaException("theme-doesnt-exist");

            foreach (var siteTheme in await unitOfWork.SiteThemeRepository.GetThemes())
            {
                siteTheme.IsDefault = (siteTheme.Id == themeId);
                unitOfWork.SiteThemeRepository.Update(siteTheme);
            }

            if (!unitOfWork.HasChanges()) return;
            await unitOfWork.CommitAsync(ct);
        }
        catch (Exception)
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }
}
