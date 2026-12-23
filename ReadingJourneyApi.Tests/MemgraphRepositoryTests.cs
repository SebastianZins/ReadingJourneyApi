using Neo4j.Driver;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Models.Base;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Repositories.Base;
using Xunit;

namespace ReadingJourneyApi.Tests;

public class MemgraphRepositoryTests
{
    private const long CurrentTime = 1_798_000_000_123;
    private const long OriginalTime = 1_798_000_000_000;

    private class TestRelationship() : GraphRelationship("Contains_Edition");

    private class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            DateTimeOffset.FromUnixTimeMilliseconds(CurrentTime);
    }

    private class Repository(IGraphExecutor executor)
        : MemgraphRepository<LibraryItem>(executor, new FixedClock())
    {
        public Task MergeForUser(Guid ownerId, LibraryItem item, CancellationToken ct)
        {
            return MergeRelated<User, TestRelationship>(ownerId, item, ct);
        }

        public Task<bool> ChangeLink(Guid itemId, Guid userId, bool remove, CancellationToken ct)
        {
            return Link<User, TestRelationship>(itemId, userId, remove, ct);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ByIdReturnsMappedNodeOrNullAndUsesAnIdReadLock(bool found)
    {
        Guid id = Guid.NewGuid();
        IRecord row = GraphTestExecutor.NodeRow(
            "n",
            new()
            {
                ["id"] = id.ToString("D"),
                ["bookId"] = "provider-id",
                ["title"] = "A reader's edition",
                ["isHidden"] = false,
                ["totalPages"] = 250L,
                ["authors"] = new List<object> { "First author", "Second author" },
                ["createdAt"] = OriginalTime,
                ["updatedAt"] = CurrentTime,
            }
        );
        var executor = new GraphTestExecutor(found ? [row] : []);
        var repository = new Repository(executor);
        using var cancellation = new CancellationTokenSource();

        LibraryItem? result = await repository.ById(id, cancellation.Token);

        if (found)
        {
            Assert.NotNull(result);
            Assert.Equal(id, result.Id);
            Assert.Equal("provider-id", result.BookId);
            Assert.Equal("A reader's edition", result.Title);
            Assert.Equal(250, result.TotalPages);
            Assert.Equal(["First author", "Second author"], result.Authors);
            Assert.Null(result.Subtitle);
            Assert.Equal(OriginalTime, result.CreatedAt);
            Assert.Equal(CurrentTime, result.UpdatedAt);
        }
        else
        {
            Assert.Null(result);
        }

        GraphCommand command = Assert.Single(executor.Commands);
        Assert.Equal("MATCH (n:LibraryItem) WHERE n.id = $p0 RETURN n LIMIT 2", command.Text);
        Assert.Equal(id.ToString("D"), Assert.Single(command.Parameters).Value);
        Assert.Equal(new GraphKey("LibraryItem", id), Assert.Single(command.Keys));
        Assert.False(command.Write);
        Assert.Equal(cancellation.Token, executor.LastToken);
    }

    [Fact]
    public async Task CreateBindsPropertiesAndStampsBothTimestamps()
    {
        var executor = new GraphTestExecutor(GraphTestExecutor.Row("n.id", "created"));
        var repository = new Repository(executor);
        var item = NewItem();
        using var cancellation = new CancellationTokenSource();

        await repository.Create(item, cancellation.Token);

        GraphCommand command = Assert.Single(executor.Commands);
        Assert.Equal("CREATE (n:LibraryItem) SET n = $props RETURN n.id", command.Text);
        Assert.Equal(item.Id.ToString("D"), command.Parameters["id"]);
        var properties = Assert.IsType<Dictionary<string, object>>(command.Parameters["props"]);
        Assert.Equal(item.Id.ToString("D"), properties["id"]);
        Assert.Equal(item.BookId, properties["bookId"]);
        Assert.Equal(item.Title, properties["title"]);
        Assert.Equal(item.Authors, properties["authors"]);
        Assert.Equal(item.TotalPages, properties["totalPages"]);
        Assert.Equal(CurrentTime, properties["createdAt"]);
        Assert.Equal(CurrentTime, properties["updatedAt"]);
        Assert.DoesNotContain("subtitle", properties.Keys);
        Assert.DoesNotContain(item.Title, command.Text);
        Assert.Equal(CurrentTime, item.CreatedAt);
        Assert.Equal(CurrentTime, item.UpdatedAt);
        Assert.True(command.Write);
        Assert.Equal(new GraphKey("LibraryItem", item.Id), Assert.Single(command.Keys));
        Assert.Equal(cancellation.Token, executor.LastToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateReportsWhetherTheNodeMatchedAndKeepsCreationTime(bool matched)
    {
        var item = NewItem();
        item.Title = "Revised title";
        var executor = new GraphTestExecutor(
            matched ? [GraphTestExecutor.Row("n.id", item.Id.ToString("D"))] : []
        );
        var repository = new Repository(executor);

        bool result = await repository.Update(item, default);

        Assert.Equal(matched, result);
        GraphCommand command = Assert.Single(executor.Commands);
        Assert.Equal("MATCH (n:LibraryItem {id:$id}) SET n = $props RETURN n.id", command.Text);
        Assert.Equal(item.Id.ToString("D"), command.Parameters["id"]);
        var properties = Assert.IsType<Dictionary<string, object>>(command.Parameters["props"]);
        Assert.Equal("Revised title", properties["title"]);
        Assert.Equal(OriginalTime, properties["createdAt"]);
        Assert.Equal(CurrentTime, properties["updatedAt"]);
        Assert.Equal(OriginalTime, item.CreatedAt);
        Assert.Equal(CurrentTime, item.UpdatedAt);
        Assert.True(command.Write);
        Assert.Equal(new GraphKey("LibraryItem", item.Id), Assert.Single(command.Keys));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteReportsWhetherTheNodeMatchedAndDeletesOnlyThatNode(bool matched)
    {
        Guid id = Guid.NewGuid();
        var executor = new GraphTestExecutor(matched ? [GraphTestExecutor.Row("result", 1L)] : []);
        var repository = new Repository(executor);

        bool result = await repository.Delete(id, default);

        Assert.Equal(matched, result);
        GraphCommand command = Assert.Single(executor.Commands);
        Assert.Equal("MATCH (n:LibraryItem {id:$id}) DELETE n RETURN 1", command.Text);
        Assert.Equal(id.ToString("D"), Assert.Single(command.Parameters).Value);
        Assert.True(command.Write);
        Assert.Equal(new GraphKey("LibraryItem", id), Assert.Single(command.Keys));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task LinkMatchesBothEndpointsAndReportsWhetherTheRelationshipWasWritten(
        bool remove,
        bool matched
    )
    {
        Guid from = Guid.NewGuid();
        Guid to = Guid.NewGuid();
        var executor = new GraphTestExecutor(matched ? [GraphTestExecutor.Row("result", 1L)] : []);
        var repository = new Repository(executor);

        bool result = await repository.ChangeLink(from, to, remove, default);

        Assert.Equal(matched, result);
        GraphCommand command = Assert.Single(executor.Commands);
        const string endpoints = "MATCH (a:LibraryItem {id:$from}), (b:User {id:$to}) ";
        const string relationship = "(a)-[r:Contains_Edition]->(b)";
        string write = remove
            ? $"MATCH {relationship} DELETE r"
            : $"MERGE {relationship} ON CREATE SET r.createdAt=$now SET r.updatedAt=$now";
        Assert.Equal(endpoints + write + " RETURN 1", command.Text);
        Assert.Equal(from.ToString("D"), command.Parameters["from"]);
        Assert.Equal(to.ToString("D"), command.Parameters["to"]);
        if (!remove)
        {
            Assert.Equal(CurrentTime, command.Parameters["now"]);
        }

        Assert.True(command.Write);
        Assert.Equal([new GraphKey("LibraryItem", from), new GraphKey("User", to)], command.Keys);
    }

    [Theory]
    [InlineData(OriginalTime)]
    [InlineData(CurrentTime)]
    public async Task MergeRelatedUpsertsInOneCommandAndUsesPersistedCreationTime(
        long persistedTime
    )
    {
        Guid ownerId = Guid.NewGuid();
        var item = NewItem();
        var executor = new GraphTestExecutor(GraphTestExecutor.Row("createdAt", persistedTime));
        var repository = new Repository(executor);

        await repository.MergeForUser(ownerId, item, default);

        GraphCommand command = Assert.Single(executor.Commands);
        Assert.Equal(
            "MATCH (a:User {id:$sourceId}) MERGE (a)-[:Contains_Edition]->(n:LibraryItem {id:$id}) WITH n, coalesce(n.createdAt, $now) AS createdAt SET n = $props SET n.createdAt = createdAt RETURN createdAt",
            command.Text
        );
        Assert.Equal(ownerId.ToString("D"), command.Parameters["sourceId"]);
        Assert.Equal(item.Id.ToString("D"), command.Parameters["id"]);
        Assert.Equal(CurrentTime, command.Parameters["now"]);
        var properties = Assert.IsType<Dictionary<string, object>>(command.Parameters["props"]);
        Assert.DoesNotContain("createdAt", properties.Keys);
        Assert.Equal(CurrentTime, properties["updatedAt"]);
        Assert.Equal(item.BookId, properties["bookId"]);
        Assert.Equal(persistedTime, item.CreatedAt);
        Assert.Equal(CurrentTime, item.UpdatedAt);
        Assert.True(command.Write);
        Assert.Equal(
            [new GraphKey("User", ownerId), new GraphKey("LibraryItem", item.Id)],
            command.Keys
        );
    }

    [Fact]
    public async Task MergeRelatedWithoutAnOwnerResultLeavesTheModelUntouched()
    {
        var executor = new GraphTestExecutor();
        var repository = new Repository(executor);
        var item = NewItem();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            repository.MergeForUser(Guid.NewGuid(), item, default)
        );

        Assert.Single(executor.Commands);
        Assert.Equal(OriginalTime, item.CreatedAt);
        Assert.Equal(OriginalTime, item.UpdatedAt);
    }

    /// <summary>Creates a library node with fixed timestamps and optional fields left empty.</summary>
    private static LibraryItem NewItem()
    {
        return new LibraryItem
        {
            BookId = "provider-id",
            Title = "A reader's edition",
            IsHidden = false,
            TotalPages = 250,
            Authors = ["An author"],
            CreatedAt = OriginalTime,
            UpdatedAt = OriginalTime,
        };
    }
}
