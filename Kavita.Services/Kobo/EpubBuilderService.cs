using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HtmlAgilityPack;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.API.Services.Kobo;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Person;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Extensions;
using Kavita.Models.Images;
using Kavita.Models.Kobo;
using Kavita.Services.Extensions;
using Kavita.Services.Helpers.Kobo;
using Microsoft.Extensions.Logging;
using Nager.ArticleNumber;
using OfficeIMO.Epub;

namespace Kavita.Services.Kobo;



public class EpubBuilderService(IUnitOfWork unitOfWork, IDirectoryService directoryService, IImagePipeline imagePipeline,
    ILocalizationService localizationService, ILogger<EpubBuilderService> logger) : IEpubBuilderService
{
    private const string GlobalStyles = """
                                @page { margin: 0; }
                                html, body { margin: 0; padding: 0; width: 100%; height: 100%; overflow: hidden; }
                                .page { width: 100%; height: 100%; }
                                .page img { display: block; width: 100%; height: 100%; }
                                """;
    private const string XhtmlMediaType = "application/xhtml+xml";
    private const int MaxParallelRenders = 4;
    private const long OverheadBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Part of the Kobo file cache key. Bump it when the built epub changes for the same chapter and settings, or the
    /// files already cached in temp keep being served
    /// </summary>
    public const int BuildVersion = 2;

    public async Task<string> BuildEpubAsync(BuildEpubOptions options, int userId, CancellationToken ct = default)
    {
        logger.LogDebug("Building kepub file");
        var chapterDto = options.Chapter;
        var title = ToXmlText(options.BookTitle) ?? ToXmlText(chapterDto.Range) ?? chapterDto.Id.ToString(CultureInfo.InvariantCulture);
        var language = ToXmlText(chapterDto.Language) ?? "en";
        var extension = options.Render.Format.GetExtension();

        var sw = Stopwatch.StartNew();
        var rendered = RenderPages(options, ct);
        logger.LogDebug("Took {Time}ms to render {Count} pages", sw.ElapsedMilliseconds, options.Pages.Count);

        var contentBytes = rendered.Sum(r => (long) r.Image.Data.Length);
        // OfficeIMO writes the zip to a MemoryStream, which can't pass Array.MaxLength
        var limit = Math.Min(contentBytes * 2 + OverheadBytes, Array.MaxLength);
        if (contentBytes + OverheadBytes > Array.MaxLength)
        {
            logger.LogWarning("Chapter {ChapterId} renders to {SizeMiB} MiB across {PageCount} pages ({Format}, quality {Quality}), " +
                              "more than the {MaxMiB} MiB a Kobo epub can be built in. The build will fail, lower the Kobo image quality or split the chapter",
                chapterDto.Id, contentBytes / 1024 / 1024, options.Pages.Count, options.Render.Format, options.Render.Quality,
                (Array.MaxLength - OverheadBytes) / 1024 / 1024);
        }

        // OfficeIMO caps what a publication holds at 256 MiB by default, which a volume of high quality pages exceedes
        var publication = EpubPublication.Create(title, language, retentionLimits: new EpubPublicationLoadOptions
        {
            MaxExpandedBytes = limit,
            MaxEntries = rendered.Count * 2 + 100,
        });

        SetupEpub(options, publication);
        AddMetadata(publication, chapterDto);
        await AddCoverImage(options, ct, chapterDto, publication, extension);

        var imageMediaType = DownloadService.GetContentTypeFromFile(extension);
        var pageList = new List<EpubNavigationEntry>(options.Pages.Count);

        foreach (var part in rendered)
        {
            var entry = AddPage(part, extension, imageMediaType, language, publication);
            if (part.IsFirstPart)
            {
                pageList.Add(entry);
            }

            ct.ThrowIfCancellationRequested();
        }
        logger.LogDebug("Took {Time}ms to add pages", sw.ElapsedMilliseconds);

        var tableOfContents = await BuildTableOfContents(options.Pages.Count, userId);
        publication.SetNavigation(tableOfContents, pageList);

        sw.Restart();

        var saveOptions = new EpubSaveOptions
        {
            CompressEntries = false, // JPEGs barely deflate
            MaxOutputBytes = limit,
            MaxExpandedBytes = limit,
        };
        (await publication.SaveAsync(options.OutputPath, saveOptions, ct)).ThrowIfLoss();

        logger.LogDebug("Took {Time}ms to write epub", sw.ElapsedMilliseconds);

        return options.OutputPath;
    }

    /// <remarks>The Kobo lists the ToC, not the page-list, so every page gets a ToC entry, as a native CBZ shows them</remarks>
    private async Task<List<EpubNavigationEntry>> BuildTableOfContents(int pageCount, int userId)
    {
        var entries = new List<EpubNavigationEntry>(pageCount);
        for (var page = 0; page < pageCount; page++)
        {
            var label = await localizationService.TranslateAsync(userId, "toc-page", page + 1);
            entries.Add(new EpubNavigationEntry(label, KoboEpubHelper.GetPath(page)));
        }

        return entries;
    }

    /// <summary>
    /// Every epub page in reading order. A spread that was split or rotated gives more than one part for its page
    /// </summary>
    private List<RenderedPart> RenderPages(BuildEpubOptions options, CancellationToken ct)
    {
        var perPage = new RenderedPart[options.Pages.Count][];
        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, MaxParallelRenders),
            CancellationToken = ct,
        };

        Parallel.For(0, options.Pages.Count, parallelOptions, page =>
        {
            perPage[page] = RenderPage(options, page);
        });

        return perPage.SelectMany(parts => parts).ToList();
    }

    private RenderedPart[] RenderPage(BuildEpubOptions options, int page)
    {
        var source = new ImageSource.FromFile(options.Pages[page]);
        var leadingSteps = PlanParts(options, source);

        // One epub page per planned step: null renders the page as is, a half or a rotation runs before the profile's steps
        var parts = new RenderedPart[leadingSteps.Count];
        for (var i = 0; i < leadingSteps.Count; i++)
        {
            var render = leadingSteps[i] is { } step
                ? options.Render with { Steps = [step, ..options.Render.Steps] }
                : options.Render;

            parts[i] = new RenderedPart(page, i + 1, imagePipeline.Render(source, render));
        }

        return parts;
    }

    private IReadOnlyList<IImageStep?> PlanParts(BuildEpubOptions options, ImageSource source)
    {
        if (options.Spreads is not { Mode: not KoboSpreadMode.Leave } spreads) return [null];

        var header = imagePipeline.Inspect(source);
        if (header == null) return [null];

        return KoboSpreadPlanner.Plan(header.Width, header.Height, spreads.ScreenWidth, spreads.ScreenHeight,
            spreads.Mode, options.ReadingDirection);
    }


    private static void SetupEpub(BuildEpubOptions options, EpubPublication publication)
    {
        publication.AddStylesheet("style", "EPUB/style.css", GlobalStyles);
        publication.SetRenditionLayout(EpubRenditionLayout.PrePaginated);
        publication.SetMetadataProperty("rendition:spread", "none");


        if (options.ReadingDirection == ReadingDirection.RightToLeft)
        {
            publication.PageProgressionDirection = "rtl";
        }
    }

    private async Task AddCoverImage(BuildEpubOptions options, CancellationToken ct, ChapterDto chapterDto,
        EpubPublication publication, string extension)
    {
        var cover = await unitOfWork.ChapterRepository.GetChapterCoverImageAsync(chapterDto.Id, ct);
        var path = Path.Join(directoryService.CoverImageDirectory, cover);

        if (chapterDto.HasCoverImage && File.Exists(path))
        {
            var source = new ImageSource.FromFile(path);
            var coverImageResult = imagePipeline.Render(source, options.Render);
            var mediaEncoding = DownloadService.GetContentTypeFromFile(options.Render.Format.GetExtension());

            publication.AddResource("cover", $"EPUB/images/cover{extension}", mediaEncoding, coverImageResult.Data);
            publication.SetCoverImage("cover");
        }
    }

    /// <remarks>
    /// Pages are written as whole XHTML and added as plain resources
    /// </remarks>
    private static EpubNavigationEntry AddPage(RenderedPart part, string extension, string imageMediaType, string language,
        EpubPublication publication)
    {
        var image = part.Image;
        var index = part.Page + 1;
        var suffix = part.IsFirstPart ? string.Empty : $"-{part.Part}";
        var pageId = $"page_{index:D4}{suffix}";
        var imageId = $"image-{index:D4}{suffix}";
        var imageFile = $"{imageId}{extension}";
        var sectionPath = KoboEpubHelper.GetPath(part.Page, part.Part);
        var title = $"Page {index}";

        // We can't use SetFixedLayoutMode due to OfficeIMO validating whole package every page, taking minutes (https://github.com/EvotecIT/OfficeIMO/issues/3711)
        publication.AddResource(imageId, $"EPUB/images/{imageFile}", imageMediaType, image.Data);
        publication.AddResource(pageId, sectionPath, XhtmlMediaType,
            Encoding.UTF8.GetBytes(BuildPageXhtml(title, language, imageFile, image.Width, image.Height)));
        publication.AddSpineItem(pageId);

        return new EpubNavigationEntry(index.ToString(CultureInfo.InvariantCulture), sectionPath);
    }


    private static string BuildPageXhtml(string title, string language, string imageFile, int width, int height)
    {
        // No DOCTYPE: OfficeIMO reads content with DtdProcessing.Prohibit and rejects it
        return $"""
                <?xml version="1.0" encoding="utf-8"?>
                <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops" xml:lang="{SecurityElement.Escape(language)}">
                <head>
                <title>{title}</title>
                <link rel="stylesheet" type="text/css" href="style.css"/>
                <meta name="viewport" content="width={width}, height={height}"/>
                </head>
                <body><div class="page"><img src="images/{imageFile}" alt="" width="{width}" height="{height}"/></div></body>
                </html>
                """;
    }

    private static void AddMetadata(EpubPublication publication, ChapterDto chapterDto)
    {
        AddPersonAttribution(publication, chapterDto.Writers, PersonRole.Writer, "aut", isCreator: true);
        AddPersonAttribution(publication, chapterDto.Pencillers, PersonRole.Penciller, "art", isCreator: true);
        AddPersonAttribution(publication, chapterDto.Inkers, PersonRole.Inker, "art", isCreator: false);
        AddPersonAttribution(publication, chapterDto.Colorists, PersonRole.Colorist, "clr", isCreator: false);
        AddPersonAttribution(publication, chapterDto.Letterers, PersonRole.Letterer, "ill", isCreator: false);
        AddPersonAttribution(publication, chapterDto.CoverArtists, PersonRole.CoverArtist, "cov", isCreator: false);
        AddPersonAttribution(publication, chapterDto.Editors, PersonRole.Editor, "edt", isCreator: false);
        AddPersonAttribution(publication, chapterDto.Translators, PersonRole.Translator, "trl", isCreator: false);

        var publisher = chapterDto.Publishers.Select(p => ToXmlText(p.Name)).FirstOrDefault(name => name != null);
        var publisherInfo = new EpubPublicationDetails()
        {
            PublicationDate = chapterDto.ReleaseDate == DateTime.MinValue ? null : chapterDto.ReleaseDate,
        };
        if (publisher != null)
        {
            publisherInfo.Publisher = publisher;
        }

        if (!string.IsNullOrWhiteSpace(chapterDto.Summary))
        {
            publisherInfo.Description = ToXmlText(HtmlHelper.ToPlainText(chapterDto.Summary));
        }

        publication.SetPublicationDetails(publisherInfo);

        var isbn = ToXmlText(chapterDto.ISBN);
        if (!string.IsNullOrEmpty(isbn))
        {
            var isIsbn10 = ArticleNumberHelper.IsValidIsbn10(isbn);
            var isIsbn13 = ArticleNumberHelper.IsValidIsbn13(isbn);

            EpubIdentifierKind kind = EpubIdentifierKind.Unspecified;
            if (isIsbn10) kind = EpubIdentifierKind.Isbn10;
            else if (isIsbn13) kind = EpubIdentifierKind.Isbn13;

            publication.AddIdentifier("isbn", new EpubIdentifierMetadata()
            {
                Value = isbn,
                Kind = kind
            });
        }

        // Genres/Tags -> Subject
        var allTags = chapterDto.Genres.Select(g => g.Title).Concat(chapterDto.Tags.Select(t => t.Title))
            .Select(ToXmlText)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var index = 1;
        foreach (var tag in allTags)
        {
            publication.AddSubject($"tag-{index}", new EpubSubjectMetadata()
            {
                Text = tag
            });
            index++;
        }

    }

    private static void AddPersonAttribution(EpubPublication publication, ICollection<PersonDto> people,
        PersonRole role, string marcRole, bool isCreator)
    {
        var index = 1;
        foreach (var name in people.Select(p => ToXmlText(p.Name)).OfType<string>())
        {
            var id = $"{role}-{index}";
            var metadata = new EpubContributorMetadata
            {
                Name = name,
                MarcRoles = [marcRole],
            };

            if (isCreator)
            {
                publication.AddCreator(id, metadata);
            }
            else
            {
                publication.AddContributor(id, metadata);
            }

            index++;
        }
    }

    /// <returns>Null when nothing is left, as OfficeIMO throws on blank metadata</returns>
    private static string? ToXmlText(string? text)
    {
        var cleaned = text?.RemoveInvalidXmlChars();
        return string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
    }

    /// <param name="Page">0-based Kavita page</param>
    /// <param name="Part">1 for the page itself or a spread's first part, 2 and up for the rest of the spread</param>
    private readonly record struct RenderedPart(int Page, int Part, ImageRenderResult Image)
    {
        public bool IsFirstPart => Part == 1;
    }
}
