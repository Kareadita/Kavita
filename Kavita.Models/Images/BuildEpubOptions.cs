using System.Collections.Generic;
using Kavita.Models.DTOs;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Kobo;

namespace Kavita.Models.Images;
#nullable enable

/// <param name="Spreads">Null keeps every page as it is</param>
public sealed record BuildEpubOptions(string BookTitle, List<string> Pages, ImageRender Render,
    ReadingDirection ReadingDirection, ChapterDto Chapter, string OutputPath, KoboSpreadSettings? Spreads = null);
