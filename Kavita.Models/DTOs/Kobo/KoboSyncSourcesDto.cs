using System.Collections.Generic;

namespace Kavita.Models.DTOs.Kobo;
#nullable enable

/// <summary>
/// The collections and reading lists whose books the user's Kobo sync sends to their devices. Empty when the user has
/// no Kobo set up
/// </summary>
public sealed record KoboSyncSourcesDto
{
    public List<int> CollectionIds { get; init; } = [];
    public List<int> ReadingListIds { get; init; } = [];
}
