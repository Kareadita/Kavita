using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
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
            // NOTE: OrderBy warning being thrown here even if query has the orderby statement
            var countTask = source.CountAsync(ct);
            var itemsTask = source.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(ct);

            await Task.WhenAll(countTask, itemsTask);

            return PagedList<T>.Create(itemsTask.Result, countTask.Result, pageNumber, pageSize);
        }

        /// <summary>
        /// Counts and pages the ids of <paramref name="ordered"/>, then loads only that page's rows and returns them in its order
        /// </summary>
        /// <remarks>
        /// Queries split by default (ApplicationServiceExtensions), so projecting collections straight off a filtered, sorted
        /// query re-runs the whole filter and sort once per collection
        /// </remarks>
        public static async Task<PagedList<T>> CreateByIdAsync<TEntity>(IQueryable<TEntity> ordered, Expression<Func<TEntity, int>> id,
            Func<List<int>, IQueryable<T>> loadPage, Func<T, int> idOf, UserParams userParams, CancellationToken ct = default)
        {
            var total = await ordered.CountAsync(ct);
            var pageIds = await ordered
                .Skip((userParams.PageNumber - 1) * userParams.PageSize)
                .Take(userParams.PageSize)
                .Select(id)
                .ToListAsync(ct);

            var rows = (await loadPage(pageIds).ToListAsync(ct)).ToDictionary(idOf);

            return PagedList<T>.Create(pageIds.Where(rows.ContainsKey).Select(rowId => rows[rowId]), total, userParams);
        }
    }
}
