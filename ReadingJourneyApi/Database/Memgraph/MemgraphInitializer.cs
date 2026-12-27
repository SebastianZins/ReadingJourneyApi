using Neo4j.Driver;
using ReadingJourneyApi.Interfaces.Database;

namespace ReadingJourneyApi.Database.Memgraph;

public sealed class MemgraphInitializer(IDriver driver) : IGraphInitializer
{
    /// <summary>Creates the constraints and lookup indexes for user and library nodes.</summary>
    public async Task Initialize(CancellationToken ct)
    {
        await using IAsyncSession session = driver.AsyncSession();
        foreach (string? statement in new[]{
 "CREATE CONSTRAINT ON (u:User) ASSERT u.id IS UNIQUE",
 "CREATE CONSTRAINT ON (u:User) ASSERT u.mail IS UNIQUE",
 "CREATE INDEX ON :User(id)",
 "CREATE INDEX ON :User(mail)",
 "CREATE CONSTRAINT ON (item:LibraryItem) ASSERT item.id IS UNIQUE",
 "CREATE INDEX ON :LibraryItem(id)",
 "CREATE CONSTRAINT ON (item:LibraryItem) ASSERT item.bookId IS UNIQUE",
 "CREATE INDEX ON :LibraryItem(bookId)"})
        {
            ct.ThrowIfCancellationRequested();
            await (await session.RunAsync(statement)).ConsumeAsync();
        }
    }
}
