using Neo4j.Driver;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Models.Base;
using ReadingJourneyApi.Models.Memgraph;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Repositories.Memgraph;
using Xunit;

namespace ReadingJourneyApi.Tests;

public sealed class GraphTests
{
    private class ReadingRelationship() : GraphRelationship("READS");

    sealed class Capture : IGraphExecutor
    {
        public GraphCommand? Last;

        public Task<List<T>> Run<T>(
            GraphCommand command,
            Func<IRecord, T> map,
            CancellationToken ct
        )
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
        await client
            .Match<User>("u")
            .Where(u => u.Id == id)
            .And(u => u.Mail == mail)
            .OrderByDescending(u => u.CreatedAt)
            .Skip(1)
            .Limit(5)
            .Return("u")
            .ToListAsync();
        var query = db.Last!;
        Assert.Equal(
            "MATCH (u:User) WHERE u.id = $p0 AND u.mail = $p1 RETURN u ORDER BY u.createdAt DESC SKIP 1 LIMIT 5",
            query.Text
        );
        Assert.Equal(mail, query.Parameters["p1"]);
        Assert.Equal(id.ToString(), query.Parameters["p0"]);
        Assert.Equal(id, query.Keys.Single().Id);
        Assert.Throws<ArgumentException>(() => client.Match<User>("not valid"));
        Assert.Null(
            client
                .Match<User>("u")
                .Where(u => u.Id == id)
                .Or(u => u.Mail == mail)
                .Build()
                .Keys.Single()
                .Id
        );
    }

    /// <summary>Checks that traversal uses the configured Memgraph name and locks both endpoints.</summary>
    [Fact]
    public void TraversalUsesConfiguredNameAndProtectsBothEnds()
    {
        var id = Guid.CreateVersion7();
        var source = new GraphClient(new Capture()).Match<User>("a").Where(a => a.Id == id);
        var query = source.Outgoing<ReadingRelationship, User>("b").Build();
        Assert.Equal("MATCH (a:User)-[:READS]->(b:User) WHERE a.id = $p0 RETURN b", query.Text);
        Assert.Equal(2, query.Keys.Length);
        Assert.Equal(
            "MATCH (a:User)<-[:READS]-(b:User) WHERE a.id = $p0 RETURN b",
            source.Incoming<ReadingRelationship, User>("b").Build().Text
        );
    }

    /// <summary>Checks that list and text filters preserve ownership scope and bind values separately.</summary>
    [Fact]
    public async Task LibrarySearchBindsFiltersAndKeepsPagingStable()
    {
        var db = new Capture();
        var repository = new LibraryRepository(db, TimeProvider.System);
        Guid userId = Guid.NewGuid();
        Guid itemId = Guid.NewGuid();
        const string search = "O'Connor";

        await repository.GetLibraryItemsByIdsAsync(
            default,
            [itemId],
            userId,
            orderAscending: false,
            orderBy: "title",
            skip: 10,
            limit: 5,
            search: search
        );

        GraphCommand query = db.Last!;
        Assert.False(query.Write);
        Assert.Contains("(u:User)-[:HAS_IN_LIBRARY]->(item:LibraryItem)", query.Text);
        Assert.Contains("WHERE (u.id = $p0) AND item.id IN $p1 AND (", query.Text);
        Assert.Contains("coalesce(item.subtitle", query.Text);
        Assert.Contains("any(entry IN coalesce(item.authors, [])", query.Text);
        Assert.EndsWith("ORDER BY item.title DESC, item.id ASC SKIP 10 LIMIT 5", query.Text);
        Assert.DoesNotContain(search, query.Text);
        Assert.Equal(userId.ToString(), query.Parameters["p0"]);
        Assert.Equal(itemId.ToString(), Assert.Single((object[])query.Parameters["p1"]));
        Assert.Equal(search, query.Parameters["p2"]);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.GetLibraryItemsByIdsAsync(
                default,
                [itemId],
                userId,
                orderBy: "title DESC RETURN u"
            )
        );

        await repository.GetLibraryItemsByBookIdsAsync(
            ["provider-id"],
            userId,
            default,
            search: " "
        );
        Assert.Contains("item.bookId IN $p1", db.Last!.Text);
        Assert.DoesNotContain("CONTAINS", db.Last.Text);
    }

    /// <summary>Checks that point writes reserve both endpoints and update only the requested fields.</summary>
    [Fact]
    public async Task LibraryVisibilityRatingAndCommentsAreUserScoped()
    {
        var db = new Capture();
        var repository = new LibraryRepository(db, TimeProvider.System);
        Guid userId = Guid.NewGuid();
        Guid itemId = Guid.NewGuid();

        await repository.HideFromLibraryAsync(itemId, userId, default);
        GraphCommand query = db.Last!;
        Assert.True(query.Write);
        Assert.Equal(
            [new GraphKey("User", userId), new GraphKey("LibraryItem", itemId)],
            query.Keys
        );
        Assert.EndsWith(
            "WHERE (u.id = $p0) AND item.id = $p1 SET item.isHidden = $p2, item.updatedAt = $p3 RETURN 1",
            query.Text
        );
        Assert.True(Assert.IsType<bool>(query.Parameters["p2"]));

        await repository.ShowInLibraryAsync(itemId, userId, default);
        Assert.False(Assert.IsType<bool>(db.Last!.Parameters["p2"]));

        await repository.UpdateCommentAsync(itemId, userId, "A reader's note", default);
        Assert.Contains("SET item.comment = $p2", db.Last!.Text);
        Assert.Equal("A reader's note", db.Last.Parameters["p2"]);

        await repository.UpdateRatingAsync(itemId, userId, null, default);
        Assert.Contains("SET item.rating = $p2", db.Last!.Text);
        Assert.Null(db.Last.Parameters["p2"]);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.UpdateRatingAsync(itemId, userId, 6, default)
        );
    }

    /// <summary>Checks that deleting a single item or all items always requires the user's relationship.</summary>
    [Fact]
    public async Task LibraryHardDeletesOnlyMatchOwnedItems()
    {
        var db = new Capture();
        var repository = new LibraryRepository(db, TimeProvider.System);
        Guid userId = Guid.NewGuid();
        Guid itemId = Guid.NewGuid();

        Assert.Null(await repository.GetLibraryItemByIdAsync(itemId, userId, default));
        Assert.EndsWith("AND item.id = $p1 RETURN item LIMIT 2", db.Last!.Text);
        Assert.Null(await repository.GetLibraryItemByBookIdAsync("provider-id", userId, default));
        Assert.EndsWith("AND item.bookId = $p1 RETURN item LIMIT 2", db.Last!.Text);

        await repository.RemoveFromLibraryByIdAsync(itemId, userId, default);
        Assert.EndsWith("AND item.id = $p1 DETACH DELETE item RETURN 1", db.Last!.Text);
        await repository.RemoveFromLibraryByBookIdAsync("provider-id", userId, default);
        Assert.EndsWith("AND item.bookId = $p1 DETACH DELETE item RETURN 1", db.Last!.Text);
        await repository.RemoveAllFromUserLibraryAsync(userId, default);
        Assert.Equal(
            "MATCH (u:User)-[:HAS_IN_LIBRARY]->(item:LibraryItem) WHERE u.id = $p0 DETACH DELETE item RETURN 1",
            db.Last!.Text
        );
        Assert.True(db.Last.Write);
    }

    /// <summary>Checks that the upsert uses one command and cannot create an orphan entry.</summary>
    [Fact]
    public async Task LibraryUpsertMatchesOwnerBeforeMergingItem()
    {
        var db = new Capture();
        var repository = new LibraryRepository(db, TimeProvider.System);
        var item = new LibraryItem
        {
            BookId = "provider-id",
            IsHidden = false,
            TotalPages = 250,
            Authors = ["An author"],
        };
        Guid owner = Guid.NewGuid();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            repository.AddToLibraryAsync(item, owner, default)
        );

        GraphCommand query = db.Last!;
        Assert.True(query.Write);
        Assert.Equal(
            [new GraphKey("User", owner), new GraphKey("LibraryItem", item.Id)],
            query.Keys
        );
        Assert.StartsWith(
            "MATCH (a:User {id:$sourceId}) MERGE (a)-[:HAS_IN_LIBRARY]->(n:LibraryItem {id:$id})",
            query.Text
        );
        Assert.Contains("coalesce(n.createdAt, $now)", query.Text);
        var props = Assert.IsType<Dictionary<string, object>>(query.Parameters["props"]);
        Assert.Equal(item.Id.ToString(), props["id"]);
        Assert.Equal(item.Authors, props["authors"]);
        Assert.False(props.ContainsKey("createdAt"));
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
        first.Dispose();
        Assert.False(writer.IsCompleted);
        second.Dispose();
        using var lease = await writer;
        Assert.False(next.IsCompleted);
        using var independent = await locks.AcquireAsync(
            [new("User", Guid.NewGuid())],
            true,
            default
        );
        lease.Dispose();
        (await next).Dispose();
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
