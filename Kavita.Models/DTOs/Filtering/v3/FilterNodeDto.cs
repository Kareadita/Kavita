using System.Text.Json.Serialization;

namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// One child of a <see cref="FilterGroupDto"/>: a rule or a nested group, told apart by <c>"type"</c>
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(FilterRuleDto), "rule")]
[JsonDerivedType(typeof(FilterGroupDto), "group")]
public abstract record FilterNodeDto;
