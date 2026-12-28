using System.ComponentModel;

namespace Kavita.Models.DTOs.Collection;
#nullable enable

public enum CollectionSort
{
    [Description("Name")]
    Name = 0,
    [Description("Series Count")]
    SeriesCount = 1,
}
