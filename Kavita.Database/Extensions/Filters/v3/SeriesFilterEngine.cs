using System;
using System.Collections.Generic;
using System.Linq;
using Kavita.Common;
using Kavita.Database.Converters;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// Runs a v3 filter against Series
/// </summary>
public static class SeriesFilterEngine
{
    /// <summary>
    /// Applies the scope and the rule tree. Library access, age restriction, sort and limit are the caller's job
    /// </summary>
    public static IQueryable<Series> Apply(IQueryable<Series> query, FilterV3RequestDto request, DataContext context, int userId)
    {
        FilterV3Validator.Validate(request);

        var root = new FilterGroupDto
        {
            Op = FilterCombination.And,
            Children = [.. request.Scope, request.Filter.Root],
        };

        return FilterQueryBuilder.ApplyTree(root, query, (rule, q) => ApplyRule(q, rule, context, userId));
    }

    private static IQueryable<Series> ApplyRule(IQueryable<Series> query, FilterRuleDto rule, DataContext context, int userId)
    {
        var field = SeriesFieldKeys.FieldsByKey[rule.Field];
        if (field == SeriesFilterField.Missing)
        {
            return FilterQueryBuilder.ApplyTree(ExpandMissing(rule), query, (r, q) =>
                ApplyRule(q, r, context, userId));
        }

        var comparison = rule.Comparison;
        var value = ConvertValue(field, rule.Value);

        return field switch
        {
            SeriesFilterField.Summary => query.HasSummary(true, comparison, (string) value),
            SeriesFilterField.SeriesName => query.HasName(true, comparison, (string) value),
            SeriesFilterField.Path => query.HasPath(true, comparison, (string) value),
            SeriesFilterField.FilePath => query.HasFilePath(true, comparison, (string) value),
            SeriesFilterField.PublicationStatus => query.HasPublicationStatus(true, comparison, (IList<PublicationStatus>) value),
            SeriesFilterField.Languages => query.HasLanguage(true, comparison, (IList<string>) value),
            SeriesFilterField.AgeRating => query.HasAgeRating(true, comparison, (IList<AgeRating>) value),
            SeriesFilterField.UserRating => query.HasRating(true, comparison, (float) value, userId),
            SeriesFilterField.Tags => query.HasTags(true, comparison, (IList<int>) value),
            SeriesFilterField.Genres => query.HasGenre(true, comparison, (IList<int>) value),
            SeriesFilterField.CollectionTags => query.HasCollectionTags(true, comparison, (IList<int>) value, userId),
            SeriesFilterField.Libraries => query.HasLibrary(true, comparison, (IList<int>) value),
            SeriesFilterField.WantToRead => query.HasWantToRead(true, comparison, (bool) value, context.AppUser
                .Where(u => u.Id == userId)
                .SelectMany(u => u.WantToRead)
                .Select(w => w.SeriesId)),
            SeriesFilterField.Translators => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Translator),
            SeriesFilterField.Characters => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Character),
            SeriesFilterField.Publisher => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Publisher),
            SeriesFilterField.Editor => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Editor),
            SeriesFilterField.CoverArtist => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.CoverArtist),
            SeriesFilterField.Letterer => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Letterer),
            SeriesFilterField.Colorist => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Colorist),
            SeriesFilterField.Inker => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Inker),
            SeriesFilterField.Imprint => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Imprint),
            SeriesFilterField.Team => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Team),
            SeriesFilterField.Location => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Location),
            SeriesFilterField.Penciller => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Penciller),
            SeriesFilterField.Writers => query.HasPeople(true, comparison, (IList<int>) value, PersonRole.Writer),
            SeriesFilterField.ReadProgress => query.HasReadingProgress(true, comparison, (float) value, userId),
            SeriesFilterField.Formats => query.HasFormat(true, comparison, (IList<MangaFormat>) value),
            SeriesFilterField.ReleaseYear => query.HasReleaseYear(true, comparison, (int) value),
            SeriesFilterField.ReadTime => query.HasAverageReadTime(true, comparison, (int) value),
            SeriesFilterField.ReadingDate => query.HasReadingDate(true, comparison, (DateTime) value, userId),
            SeriesFilterField.ReadLast => query.HasReadLast(true, comparison, (int) value, userId),
            SeriesFilterField.AverageRating => query.HasAverageRating(true, comparison, (float) value),
            SeriesFilterField.FileSize => query.HasFileSize(true, comparison, (long) value),
            SeriesFilterField.CommunityRating => query.HasCommunityRating(true, comparison, (float) value),
            SeriesFilterField.IsMatched => query.HasMatch(true, (bool) value),
            SeriesFilterField.Provider => query.HasProvider(true, comparison, (IList<MetadataProvider>) value),
            SeriesFilterField.HasExternalReviews => query.HasExternalReviews(true, (bool) value),
            SeriesFilterField.HasRecommendations => query.HasRecommendations(true, (bool) value),
            SeriesFilterField.MatchFailed => query.HasMatchFailed(true, (bool) value),
            SeriesFilterField.MetadataExpires => query.HasMetadataExpires(true, comparison, (DateTime) value),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), $"Unexpected field: {rule.Field}"),
        };
    }

    private static FilterGroupDto ExpandMissing(FilterRuleDto rule)
    {
        return new FilterGroupDto
        {
            Op = rule.Comparison == FilterComparison.MustContains ? FilterCombination.And : FilterCombination.Or,
            Children = [.. FilterV3Validator.SplitList(rule.Value)
                .Select(key => new FilterRuleDto { Field = key, Comparison = FilterComparison.IsEmpty, Value = string.Empty })],
        };
    }

    private static object ConvertValue(SeriesFilterField field, string value)
    {
        try
        {
            return SeriesFilterFieldValueConverter.ConvertValue(field, value);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            throw new KavitaException("smart-filter-invalid");
        }
    }
}
