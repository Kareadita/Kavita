using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v3;

/// <summary>
/// The section a field is listed under in a field picker. Clients show them in this order
/// </summary>
public enum FilterFieldCategory
{
    [Description("Details")]
    Details = 0,
    [Description("People")]
    People = 1,
    [Description("Publishing")]
    Publishing = 2,
    [Description("Story")]
    Story = 3,
    [Description("Genres And Tags")]
    GenresAndTags = 4,
    [Description("Ratings")]
    Ratings = 5,
    [Description("Reading")]
    Reading = 6,
    [Description("Kavita Plus")]
    KavitaPlus = 7,
    [Description("Files")]
    Files = 8,
    [Description("Other")]
    Other = 9,
}
