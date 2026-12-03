using Kavita.Models.DTOs;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Images;

namespace Kavita.Models.Kobo;
#nullable enable

/// <param name="BasePath">Kepub path without the .kepub.epub extension, the temp build file is written next to it</param>
public sealed record KoboBuildRequest(string KepubPath, string BasePath, string Title, ImageRender Render,
    ReadingDirection ReadingDirection, ChapterDto Chapter, KoboSpreadSettings Spreads);
