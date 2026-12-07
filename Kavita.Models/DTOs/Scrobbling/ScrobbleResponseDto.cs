namespace Kavita.Models.DTOs.Scrobbling;
#nullable enable

using Entities.Enums.KavitaPlus;

/// <summary>
/// Response from Kavita+ Scrobble API
/// </summary>
public sealed record ScrobbleResponseDto
{
    public bool Successful { get; set; }
    public string? ErrorMessage { get; set; }
    public string? ExtraInformation  {get; set;}
    public int RateLeft { get; set; }
    public ScrobbleFailureReason Reason { get; set; } = ScrobbleFailureReason.None;
}
