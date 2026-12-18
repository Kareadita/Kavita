using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v3;

/// <summary>
/// What a rule's <see cref="FilterRuleDto.Value"/> holds for a field. Lists are comma separated
/// </summary>
public enum FilterValueType
{
    [Description("Text")]
    Text = 0,
    [Description("Number")]
    Number = 1,
    /// <summary>
    /// A whole year, such as 2004. "Is in last" and "is not in last" take a number of years
    /// </summary>
    [Description("Year")]
    Year = 2,
    /// <summary>
    /// An ISO 8601 date, such as 2026-12-17
    /// </summary>
    [Description("Date")]
    Date = 3,
    /// <summary>
    /// A whole number of days
    /// </summary>
    [Description("Days")]
    Days = 4,
    /// <summary>
    /// <c>true</c> or <c>false</c>
    /// </summary>
    [Description("Boolean")]
    Boolean = 5,
    /// <summary>
    /// A size with an optional unit, such as 1.5 GB
    /// </summary>
    [Description("File Size")]
    FileSize = 6,
    /// <summary>
    /// Entity ids, such as genre or person ids
    /// </summary>
    [Description("Id List")]
    IdList = 7,
    /// <summary>
    /// Enum values as numbers, such as age ratings
    /// </summary>
    [Description("Enum List")]
    EnumList = 8,
    /// <summary>
    /// Text values, such as language codes
    /// </summary>
    [Description("Text List")]
    TextList = 9,
    /// <summary>
    /// Other field keys, such as <c>series.genres</c>
    /// </summary>
    [Description("Field List")]
    FieldList = 10,
}
