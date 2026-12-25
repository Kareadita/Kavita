namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// Neighbouring results of a Chapter filter that belong to the same volume, which a client can show as one card
/// </summary>
/// <param name="StartIndex">Position of the first one, from 0, in the sorted results</param>
/// <param name="Size">How many there are, at least 2</param>
public sealed record VolumeGroupDto(int StartIndex, int Size);
