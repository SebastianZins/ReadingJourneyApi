using Neo4j.Driver;
using ReadingJourneyApi.Interfaces.Database;

namespace ReadingJourneyApi.Database.Memgraph;

public sealed class MemgraphContext : IGraphExecutor
{
    private const int MaxAttempts = 3;
    private readonly IDriver driver;
    private readonly ILogger<MemgraphContext> logger;

    public MemgraphContext(IDriver driver, ILogger<MemgraphContext> logger)
    {
        this.driver = driver;
        this.logger = logger;
    }

    /// <inheritdoc/>
    public async Task<List<T>> Run<T>(
        GraphCommand command,
        Func<IRecord, T> map,
        CancellationToken ct
    )
    {
        for (int attempt = 1; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            bool committing = false;
            try
            {
                await using IAsyncSession session = driver.AsyncSession();
                await using IAsyncTransaction transaction = await session.BeginTransactionAsync(
                    command.Write ? AccessMode.Write : AccessMode.Read
                );

                List<T> rows;
                try
                {
                    ct.ThrowIfCancellationRequested();
                    IResultCursor cursor = await transaction.RunAsync(command.Text, command.Parameters);
                    rows = await cursor.ToListAsync(map);
                    ct.ThrowIfCancellationRequested();
                }
                catch (Exception original)
                {
                    try
                    {
                        await transaction.RollbackAsync();
                    }
                    catch (Exception rollback)
                    {
                        throw new AggregateException(original, rollback);
                    }

                    throw;
                }

                committing = true;
                await transaction.CommitAsync();
                return rows;
            }
            catch (Neo4jException ex) when (CanRetry(ex, committing))
            {
                if (attempt == MaxAttempts)
                    throw new GraphConflictException(ex);

                // Release the transaction and session before backing off.
                int delay = Random.Shared.Next(25, 51) * (1 << (attempt - 1));
                logger.LogWarning(
                    "Memgraph conflict on attempt {Attempt}. Retrying in {Delay} ms.",
                    attempt,
                    delay
                );
                await Task.Delay(delay, ct);
            }
        }
    }

    private static bool CanRetry(Neo4jException error, bool committing)
    {
        // A transport failure during COMMIT may mean that the write already succeeded.
        if (!committing && error is TransientException)
            return true;

        return error.Message.StartsWith(
                "Cannot resolve conflicting transactions",
                StringComparison.OrdinalIgnoreCase
            )
            || error.Message.StartsWith(
                "Unable to commit due to serialization error",
                StringComparison.OrdinalIgnoreCase
            );
    }
}

public sealed class GraphConflictException(Exception cause)
    : Exception("Memgraph could not complete the transaction after repeated conflicts.", cause);
