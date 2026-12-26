namespace Kavita.Models.DTOs.Dashboard;
#nullable enable

/// <summary>
/// A collection or reading list that a promoted filter uses and only its owner can see, so the rule finds nothing for other users
/// </summary>
public sealed record SmartFilterPrivateListDto
{
    public required int SmartFilterId { get; init; }
    /// <summary>
    /// Name of the collection or reading list
    /// </summary>
    public required string Name { get; init; }
}
