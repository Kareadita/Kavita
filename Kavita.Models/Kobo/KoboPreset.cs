using System.Collections.Generic;
using Kavita.Models.Entities.Enums;

namespace Kavita.Models.Kobo;
#nullable enable

/// <param name="Models">Values of the x-kobo-devicemodel header that map to this preset</param>
public sealed record KoboPreset(KoboDevicePreset Preset, int Width, int Height, bool IsGreyscale, IReadOnlyList<string> Models);
