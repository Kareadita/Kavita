using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v2.SortFields;

/// <remarks>v3 saved filters store the member name as a key (<c>annotation.created</c>), so renaming a member breaks them</remarks>
public enum AnnotationSortField
{
    /// <summary>
    /// Annotation Owner
    /// </summary>
    [Description("Owner")]
    Owner = 1,
    [Description("Created")]
    Created = 2,
    [Description("Last Modified")]
    LastModified = 3,
    [Description("Color")]
    Color = 4,
}
