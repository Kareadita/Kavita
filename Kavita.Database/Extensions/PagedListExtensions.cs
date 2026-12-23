using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Common.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Extensions;

public static class PagedListExtensions
{
    extension<T>(PagedList<T> pagedList)
    {
        public static async Task<PagedList<T>> CreateAsync(IQueryable<T> source, UserParams userParams, CancellationToken ct = default)
        {
            return await PagedList<T>.CreateAsync(source, userParams.PageNumber, userParams.PageSize, ct);
        }

        public static async Task<PagedList<T>> CreateAsync(IQueryable<T> source, int pageNumber, int pageSize, CancellationToken ct = default)
        {
            // SQLite runs database I/O synchronously, so the count can finish before the page query starts even without an await.
            // Await the count explicitly because EF Core allows only one active operation per DbContext.
            var count = await source.CountAsync(ct);

            // NOTE: OrderBy warning being thrown here even if query has the orderby statement
            var items = await source
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);

            return PagedList<T>.Create(items, count, pageNumber, pageSize);
        }
    }
}
