using System;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.Extensions;
#nullable enable

public static class MangaFormatExtensions
{
    /// <summary>
    /// The format a synced Kobo is told a chapter's download is in
    /// </summary>
    /// <param name="canKepubify">An epub chapter is converted to kepub before download</param>
    public static KoboFormat GetKoboFormat(this MangaFormat format, bool canKepubify)
    {
        return format switch
        {
            // Epub3FL strips a forced header/footer, all image-based media should use
            MangaFormat.Archive or MangaFormat.Image or MangaFormat.Pdf => KoboFormat.Epub3Fl,
            MangaFormat.Epub => canKepubify ? KoboFormat.Kepub : KoboFormat.Epub3,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };
    }
}
