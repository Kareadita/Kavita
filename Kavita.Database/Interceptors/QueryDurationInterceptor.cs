using System;
using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Kavita.Database.Interceptors;

public abstract class QueryDurationInterceptor : DbCommandInterceptor
{
    private readonly ConditionalWeakTable<DbCommand, ExecutedReader> _openReaders = [];

    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        _openReaders.AddOrUpdate(command, new ExecutedReader(eventData.CommandSource, eventData.Duration));
        return result;
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        DbDataReader result, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(ReaderExecuted(command, eventData, result));
    }

    public override InterceptionResult DataReaderDisposing(DbCommand command, DataReaderDisposingEventData eventData,
        InterceptionResult result)
    {
        if (_openReaders.TryGetValue(command, out var reader))
        {
            _openReaders.Remove(command);
            QueryFinished(command, reader.Source, reader.Duration + eventData.Duration);
        }

        return result;
    }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        QueryFinished(command, eventData.CommandSource, eventData.Duration);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(NonQueryExecuted(command, eventData, result));
    }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        QueryFinished(command, eventData.CommandSource, eventData.Duration);
        return result;
    }

    public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData, object? result,
        CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(ScalarExecuted(command, eventData, result));
    }

    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData)
    {
        QueryFinished(command, eventData.CommandSource, eventData.Duration);
    }

    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        CommandFailed(command, eventData);
        return Task.CompletedTask;
    }

    protected abstract void QueryFinished(DbCommand command, CommandSource source, TimeSpan ran);

    private sealed record ExecutedReader(CommandSource Source, TimeSpan Duration);
}
