using Neo4j.Driver;
public sealed class MemgraphContext(IDriver driver, IObjectLockManager locks) : IGraphExecutor
{
    public async Task<List<T>> Run<T>(GraphCommand command, Func<IRecord, T> map, CancellationToken ct)
    {
        using var lease = await locks.AcquireAsync(command.Keys, command.Write, ct);
        await using var session = driver.AsyncSession();
        for (int attempt = 0; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            await using var tx = await session.BeginTransactionAsync();
            List<T> rows;
            try
            {
                var cursor = await tx.RunAsync(command.Text, command.Parameters);
                rows = await cursor.ToListAsync(map);
                ct.ThrowIfCancellationRequested();
            }
            catch (TransientException) when (attempt < 2)
            {
                await tx.RollbackAsync();
                await Task.Delay(TimeSpan.FromMilliseconds(50 * (attempt + 1)), ct);
                continue;
            }
            catch { await tx.RollbackAsync(); throw; }
            // Never retry an ambiguous commit.
            await tx.CommitAsync();
            return rows;
        }
    }
}
