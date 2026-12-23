using System;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Kavita.Database.Tests.Extensions;

public class PagedListExtensionsTests
{
    [Fact]
    public async Task CreateAsync_AwaitsCountBeforeQueryingPage()
    {
        var interceptor = new PauseFirstReadInterceptor();
        var options = new DbContextOptionsBuilder()
            .UseSqlite("Data Source=:memory:")
            .AddInterceptors(interceptor)
            .Options;
        await using var context = new DbContext(options);
        var source = context.Database.SqlQueryRaw<int>("SELECT 1 AS Value UNION ALL SELECT 2 UNION ALL SELECT 3")
            .OrderBy(value => value);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var pageTask = PagedList<int>.CreateAsync(source, 2, 2, timeout.Token);
        await interceptor.FirstReadStarted.Task.WaitAsync(timeout.Token);
        interceptor.ResumeFirstRead.SetResult();

        var page = await pageTask;
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, page.CurrentPage);
        Assert.Equal(3, Assert.Single(page));
    }

    private sealed class PauseFirstReadInterceptor : DbCommandInterceptor
    {
        public TaskCompletionSource FirstReadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ResumeFirstRead { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (FirstReadStarted.TrySetResult())
            {
                await ResumeFirstRead.Task.WaitAsync(cancellationToken);
            }

            return result;
        }
    }
}
