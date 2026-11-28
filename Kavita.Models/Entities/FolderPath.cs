
using Kavita.Common.Extensions;

namespace Kavita.Models.Entities;

public class FolderPath
{
    public int Id { get; set; }
    public required string Path { get; set => field = value.NormalizePath(); }

    // Relationship
    public Library Library { get; set; } = null!;
    public int LibraryId { get; set; }
}
