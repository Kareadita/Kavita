using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v3;

/// <summary>
/// Where a client gets the values a field can be set to
/// </summary>
public enum FilterOptionSource
{
    /// <summary>
    /// Free input, the client offers no list
    /// </summary>
    [Description("None")]
    None = 0,
    /// <summary>
    /// A small fixed list sent with the field
    /// </summary>
    [Description("Inline")]
    Inline = 1,
    /// <summary>
    /// Too many to send, the client searches them through the options endpoint
    /// </summary>
    [Description("Search")]
    Search = 2,
}
