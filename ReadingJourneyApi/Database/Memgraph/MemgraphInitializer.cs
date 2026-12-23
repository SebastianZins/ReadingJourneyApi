using Neo4j.Driver;
using ReadingJourneyApi.Interfaces.Database;

namespace ReadingJourneyApi.Database.Memgraph;

public sealed class MemgraphInitializer(IDriver driver) : IGraphInitializer
{
    public async Task Initialize(CancellationToken ct)
    {
        await using IAsyncSession session = driver.AsyncSession();
        foreach (string? statement in new[]{
 "CREATE CONSTRAINT ON (u:User) ASSERT u.id IS UNIQUE",
 "CREATE CONSTRAINT ON (u:User) ASSERT u.mail IS UNIQUE",
 "CREATE INDEX ON :User(id)",
 "CREATE INDEX ON :User(mail)"})
        {
            ct.ThrowIfCancellationRequested();
            await (await session.RunAsync(statement)).ConsumeAsync();
        }
    }
}
