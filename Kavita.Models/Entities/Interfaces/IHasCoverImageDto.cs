namespace Kavita.Models.Entities.Interfaces;

/// <summary>
/// Indicates that the DTO has a cover image.
/// </summary>
public interface IHasCoverImageDto
{
    /// <summary>
    /// Is a CoverImage set for Entity
    /// </summary>
    public bool HasCoverImage { get; set; }
}
