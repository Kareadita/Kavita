using System.Linq;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Person;
using Kavita.Models.Entities.ReadingLists;

namespace Kavita.Database.Extensions;

public static class RestrictByLibraryExtensions
{
    public static IQueryable<Person> RestrictByLibrary(this IQueryable<Person> query, IQueryable<int> userLibs)
    {
        return query.Where(p =>
            p.ChapterPeople.Any(cp => userLibs.Contains(cp.Chapter.Volume.Series.LibraryId)) ||
            p.SeriesMetadataPeople.Any(sm => userLibs.Contains(sm.SeriesMetadata.Series.LibraryId)));
    }

    public static IQueryable<Series> RestrictByLibrary(this IQueryable<Series> query, IQueryable<int> userLibs)
    {
        return query.Where(s => userLibs.Contains(s.LibraryId));
    }

    public static IQueryable<Chapter> RestrictByLibrary(this IQueryable<Chapter> query, IQueryable<int> userLibs)
    {
        return query.Where(cp => userLibs.Contains(cp.Volume.Series.LibraryId));
    }

    public static IQueryable<SeriesMetadataPeople> RestrictByLibrary(this IQueryable<SeriesMetadataPeople> query, IQueryable<int> userLibs)
    {
        return query.Where(sm => userLibs.Contains(sm.SeriesMetadata.Series.LibraryId));
    }

    public static IQueryable<ChapterPeople> RestrictByLibrary(this IQueryable<ChapterPeople> query, IQueryable<int> userLibs)
    {
        return query.Where(cp => userLibs.Contains(cp.Chapter.Volume.Series.LibraryId));
    }

    public static IQueryable<ReadingListItem> RestrictByLibrary(this IQueryable<ReadingListItem> query, IQueryable<int> userLibs)
    {
        return query.Where(i => userLibs.Contains(i.Series.LibraryId));
    }
}
