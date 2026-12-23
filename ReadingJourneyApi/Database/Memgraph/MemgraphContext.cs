using Neo4j.Driver;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Database;

namespace ReadingJourneyApi.Database.Memgraph;

public sealed class MemgraphContext(IDriver driver, IObjectLockManager locks, ILogger<MemgraphContext> logger) : IGraphExecutor
{
    public async Task<List<T>> Run<T>(GraphCommand command, Func<IRecord, T> map, CancellationToken ct)
    {
        using IDisposable lease = await locks.AcquireAsync(command.Keys, command.Write, ct);
        await using IAsyncSession session = driver.AsyncSession();
        for (int attempt = 0; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            await using IAsyncTransaction tx = await session.BeginTransactionAsync();
            List<T> rows;
            try
            {
                IResultCursor cursor = await tx.RunAsync(command.Text, command.Parameters);
                rows = await cursor.ToListAsync(map);
                ct.ThrowIfCancellationRequested();
            }
            catch (TransientException ex) when (attempt < 2)
            {
                logger.LogWarning("Memgraph transient failure on attempt {Attempt}\n{StackTrace}", attempt + 1, ErrorLog.Stack(ex));
                await tx.RollbackAsync();
                await Task.Delay(TimeSpan.FromMilliseconds(50 * (attempt + 1)), ct);
                continue;
            }
            catch (Exception original)
            {
                try { await tx.RollbackAsync(); }
                catch (Exception rollback) { throw new AggregateException(original, rollback); }
                throw;
            }
            // Never retry an ambiguous commit.
            await tx.CommitAsync();
            return rows;
        }
    }
}
