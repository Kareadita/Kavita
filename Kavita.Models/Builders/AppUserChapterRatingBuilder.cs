#nullable enable
using System;
using Kavita.Models.Entities.User;

namespace Kavita.Models.Builders;

public class ChapterRatingBuilder : API.Helpers.Builders.IEntityBuilder<AppUserChapterRating>
{
    private readonly AppUserChapterRating _rating;
    public AppUserChapterRating Build() => _rating;

    public ChapterRatingBuilder(AppUserChapterRating? rating = null)
    {
        _rating = rating ?? new AppUserChapterRating();
    }

    public ChapterRatingBuilder WithSeriesId(int seriesId)
    {
        _rating.SeriesId = seriesId;
        return this;
    }

    public ChapterRatingBuilder WithChapterId(int chapterId)
    {
        _rating.ChapterId = chapterId;
        return this;
    }

    public ChapterRatingBuilder WithRating(int rating)
    {
        _rating.Rating = Math.Clamp(rating, 0, 5);
        _rating.HasBeenRated |= rating > 0;
        return this;
    }

    public ChapterRatingBuilder WithBody(string body)
    {
        _rating.Review = body;
        return this;
    }

    public ChapterRatingBuilder WithUserId(int userId)
    {
        _rating.AppUserId = userId;
        return this;
    }
}
