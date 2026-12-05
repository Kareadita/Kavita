using Kavita.Models.Entities.Enums;

namespace Kavita.Models.Kobo;
#nullable enable

/// <param name="ScreenWidth">The device's screen, which decides whether a page is a spread</param>
public sealed record KoboSpreadSettings(KoboSpreadMode Mode, int ScreenWidth, int ScreenHeight);
