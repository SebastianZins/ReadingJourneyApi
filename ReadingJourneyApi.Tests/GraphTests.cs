using Xunit;
using Neo4j.Driver;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Models.Memgraph;

namespace ReadingJourneyApi.Tests;

public sealed class GraphTests
{
    sealed class Reads;
    sealed class Capture : IGraphExecutor
    {
        public GraphCommand? Last;
        public Task<List<T>> Run<T>(GraphCommand command, Func<IRecord, T> map, CancellationToken ct)
        {
            Last = command;
            return Task.FromResult<List<T>>([]);
        }
    }
    [Fact]
    public async Task TypedQueriesBindValues()
    {
        var db = new Capture();
        var client = new GraphClient(db);
        var id = Guid.CreateVersion7();
        var mail = "b'ooks@example.com";
        await client.Match<User>("u").Where(u => u.Id == id).And(u => u.Mail == mail).OrderByDescending(u => u.CreatedAt).Skip(1).Limit(5).Return("u").ToListAsync();
        var query = db.Last!;
        Assert.Equal("MATCH (u:User) WHERE u.id = $p0 AND u.mail = $p1 RETURN u ORDER BY u.createdAt DESC SKIP 1 LIMIT 5", query.Text);
        Assert.Equal(mail, query.Parameters["p1"]);
        Assert.Equal(id.ToString(), query.Parameters["p0"]);
        Assert.Equal(id, query.Keys.Single().Id);
        Assert.Throws<ArgumentException>(() => client.Match<User>("not valid"));
        Assert.Null(client.Match<User>("u").Where(u => u.Id == id).Or(u => u.Mail == mail).Build().Keys.Single().Id);
    }
    [Fact]
    public void TraversalProtectsBothEnds()
    {
        var id = Guid.CreateVersion7();
        var query = new GraphClient(new Capture()).Match<User>("a").Where(a => a.Id == id).Outgoing<Reads, User>("b").Build();
        Assert.Equal("MATCH (a:User)-[:READS]->(b:User) WHERE a.id = $p0 RETURN b", query.Text);
        Assert.Equal(2, query.Keys.Length);
    }
    [Fact]
    public async Task ReadersShareAndWritersWait()
    {
        var locks = new ObjectLockManager();
        var a = new GraphKey("User", Guid.NewGuid());
        using var first = await locks.AcquireAsync([a], false, default);
        using var second = await locks.AcquireAsync([a], false, default);
        var writer = locks.AcquireAsync([a], true, default);
        var next = locks.AcquireAsync([a], false, default);
        first.Dispose(); Assert.False(writer.IsCompleted);
        second.Dispose(); using var lease = await writer;
        Assert.False(next.IsCompleted);
        using var independent = await locks.AcquireAsync([new("User", Guid.NewGuid())], true, default);
        lease.Dispose(); (await next).Dispose();
    }
    [Fact]
    public async Task CancelledMultiLockDoesNotBlockLaterReads()
    {
        var locks = new ObjectLockManager();
        var a = new GraphKey("User", Guid.NewGuid());
        var b = new GraphKey("Book", Guid.NewGuid());
        using var first = await locks.AcquireAsync([a], true, default);
        using var cts = new CancellationTokenSource();
        var both = locks.AcquireAsync([b, a], true, cts.Token);
        var scan = locks.AcquireAsync([new("Book")], false, default);
        Assert.False(scan.IsCompleted);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => both);
        (await scan).Dispose();
    }
}
