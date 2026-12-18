namespace Kavita.Models.DTOs.Filtering.v3;
#nullable enable

/// <summary>
/// One value a client can put in a rule, with its translated label
/// </summary>
/// <param name="Value">As written in <see cref="FilterRuleDto.Value"/>, such as <c>8</c> or <c>series.summary</c></param>
public sealed record FilterOptionDto(string Value, string Label);
