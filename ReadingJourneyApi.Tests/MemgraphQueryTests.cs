using Neo4j.Driver;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Models.Base;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using Xunit;

namespace ReadingJourneyApi.Tests;

public class MemgraphQueryTests
{
    private class TestRelationship() : GraphRelationship("Reads_Volume");

    private class InvalidRelationship() : GraphRelationship("invalid relationship");

    [Fact]
    public void MatchWithoutFiltersUsesLabelWideReadLock()
    {
        var executor = new GraphTestExecutor();
        GraphCommand command = new GraphClient(executor).Match<User>("_reader2").Return().Build();

        Assert.Equal("MATCH (_reader2:User) RETURN _reader2", command.Text);
        Assert.Empty(command.Parameters);
        Assert.Equal(new GraphKey("User"), Assert.Single(command.Keys));
        Assert.False(command.Write);
        Assert.Empty(executor.Commands);
    }

    [Fact]
    public void MatchBindsComparisonValuesAndAppliesAscendingOrderAndZeroPage()
    {
        var client = new GraphClient(new GraphTestExecutor());
        long start = 10;
        long end = 50;
        const string name = "O'Connor";

        GraphCommand command = client
            .Match<User>("u")
            .Where(user => user.CreatedAt >= start)
            .And(user => user.CreatedAt < end)
            .And(user => user.UpdatedAt > start)
            .And(user => user.UpdatedAt <= end)
            .And(user => user.Name != name)
            .OrderBy(user => user.CreatedAt)
            .Skip(0)
            .Limit(0)
            .Return("u")
            .Build();

        Assert.Equal(
            "MATCH (u:User) WHERE u.createdAt >= $p0 AND u.createdAt < $p1 AND u.updatedAt > $p2 AND u.updatedAt <= $p3 AND u.name <> $p4 RETURN u ORDER BY u.createdAt ASC SKIP 0 LIMIT 0",
            command.Text
        );
        Assert.Equal(5, command.Parameters.Count);
        Assert.Equal(start, command.Parameters["p0"]);
        Assert.Equal(end, command.Parameters["p1"]);
        Assert.Equal(start, command.Parameters["p2"]);
        Assert.Equal(end, command.Parameters["p3"]);
        Assert.Equal(name, command.Parameters["p4"]);
        Assert.Equal(new GraphKey("User"), Assert.Single(command.Keys));
    }

    [Fact]
    public void BuildingAndTraversingCaptureIndependentQueryState()
    {
        var client = new GraphClient(new GraphTestExecutor());
        Guid userId = Guid.NewGuid();
        var source = client.Match<User>("u").Where(user => user.Id == userId);
        GraphCommand original = source.Build();
        var target = source.Outgoing<TestRelationship, LibraryItem>("item");

        source.Or(user => user.Name == "another reader");
        target.Where(item => item.BookId, "provider-id");

        Assert.Equal("MATCH (u:User) WHERE u.id = $p0 RETURN u", original.Text);
        Assert.Equal(userId.ToString("D"), Assert.Single(original.Parameters).Value);
        Assert.Equal(new GraphKey("User", userId), Assert.Single(original.Keys));
        GraphCommand sourceCommand = source.Build();
        Assert.Equal("another reader", sourceCommand.Parameters["p1"]);
        Assert.Equal(new GraphKey("User"), Assert.Single(sourceCommand.Keys));
        GraphCommand targetCommand = target.Build();
        Assert.Contains("[:Reads_Volume]", targetCommand.Text);
        Assert.Equal("provider-id", targetCommand.Parameters["p1"]);
        Assert.Equal(
            [new GraphKey("User", userId), new GraphKey("LibraryItem")],
            targetCommand.Keys
        );
        Assert.Empty(client.Match<User>("u").Build().Parameters);
    }

    [Fact]
    public void RelatedFiltersKeepSourceDisjunctionGroupedAndReserveBothEndpoints()
    {
        var client = new GraphClient(new GraphTestExecutor());
        Guid firstUser = Guid.NewGuid();
        Guid otherUser = Guid.NewGuid();
        Guid itemId = Guid.NewGuid();

        GraphCommand command = client
            .Match<User>("u")
            .Where(user => user.Id == firstUser)
            .Or(user => user.Id == otherUser)
            .Incoming<TestRelationship, LibraryItem>("item")
            .Where(item => item.Id, itemId)
            .OrderBy("ID", descending: true)
            .Skip(2)
            .Limit(3)
            .Build();

        Assert.Equal(
            "MATCH (u:User)<-[:Reads_Volume]-(item:LibraryItem) WHERE (u.id = $p0 OR u.id = $p1) AND item.id = $p2 RETURN item ORDER BY item.id DESC SKIP 2 LIMIT 3",
            command.Text
        );
        Assert.Equal(firstUser.ToString("D"), command.Parameters["p0"]);
        Assert.Equal(otherUser.ToString("D"), command.Parameters["p1"]);
        Assert.Equal(itemId.ToString("D"), command.Parameters["p2"]);
        Assert.Equal([new GraphKey("User"), new GraphKey("LibraryItem", itemId)], command.Keys);
        Assert.False(command.Write);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void RelatedWhereInBindsEveryIdIncludingAnEmptyList(int count)
    {
        var client = new GraphClient(new GraphTestExecutor());
        Guid[] ids = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray();

        GraphCommand command = client
            .Match<User>("u")
            .Outgoing<TestRelationship, LibraryItem>("item")
            .WhereIn(item => item.Id, ids)
            .OrderBy("createdAt")
            .Build();

        Assert.EndsWith(
            "WHERE item.id IN $p0 RETURN item ORDER BY item.createdAt ASC, item.id ASC",
            command.Text
        );
        object values = Assert.Single(command.Parameters).Value;
        Assert.Equal(
            ids.Select(id => id.ToString("D")),
            Assert.IsType<object[]>(values).Cast<string>()
        );
        Assert.Equal([new GraphKey("User"), new GraphKey("LibraryItem")], command.Keys);
    }

    [Fact]
    public void BuilderRejectsInvalidFiltersAndPropertySelections()
    {
        var executor = new GraphTestExecutor();
        var client = new GraphClient(executor);
        var source = client.Match<User>("u");
        var target = source.Outgoing<TestRelationship, LibraryItem>("item");

        Assert.Throws<InvalidOperationException>(() => source.And(u => u.Name == "name"));
        Assert.Throws<InvalidOperationException>(() => source.Or(u => u.Name == "name"));
        Assert.Throws<NotSupportedException>(() => source.Where(u => u.Name.Length == 5));
        Assert.Throws<NotSupportedException>(() => source.Where(u => u.Name == null));
        Assert.Throws<NotSupportedException>(() => source.OrderBy(u => u.Name.Length));
        Assert.Throws<ArgumentException>(() => source.Return("other"));
        Assert.Throws<NotSupportedException>(() => target.Where(item => item.Title.Length, 5));
        Assert.Throws<ArgumentException>(() => target.OrderBy("authors"));
        Assert.Throws<ArgumentException>(() => target.OrderBy("unknown"));

        source.Where(u => u.Name == "first");
        Assert.Throws<InvalidOperationException>(() => source.Where(u => u.Name == "second"));
        Assert.Equal("first", Assert.Single(source.Build().Parameters).Value);
        Assert.Empty(executor.Commands);
    }

    [Fact]
    public void TraversalRejectsInvalidNamesAndPagingOnSource()
    {
        var client = new GraphClient(new GraphTestExecutor());
        var source = client.Match<User>("u");
        var target = source.Outgoing<TestRelationship, LibraryItem>("item");

        Assert.Throws<ArgumentException>(() => client.Match<User>("1invalid"));
        Assert.Throws<ArgumentException>(() =>
            source.Outgoing<TestRelationship, LibraryItem>("invalid alias")
        );
        Assert.Throws<ArgumentException>(() =>
            source.Outgoing<InvalidRelationship, LibraryItem>("item")
        );
        Assert.Throws<InvalidOperationException>(() =>
            source.Outgoing<TestRelationship, LibraryItem>("u")
        );
        Assert.Throws<InvalidOperationException>(() =>
            client.Match<User>("u").Skip(0).Outgoing<TestRelationship, LibraryItem>("item")
        );
        Assert.Throws<InvalidOperationException>(() =>
            client.Match<User>("u").Limit(1).Outgoing<TestRelationship, LibraryItem>("item")
        );
        Assert.Throws<InvalidOperationException>(() =>
            client
                .Match<User>("u")
                .OrderBy(u => u.Name)
                .Outgoing<TestRelationship, LibraryItem>("item")
        );
        Assert.Throws<ArgumentOutOfRangeException>(() => source.Skip(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.Limit(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => target.Skip(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => target.Limit(-1));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public async Task SingleOrDefaultHandlesEmptySingleAndDuplicateResults(bool related, int count)
    {
        Guid id = Guid.NewGuid();
        string alias = related ? "target" : "u";
        IRecord row = GraphTestExecutor.NodeRow(
            alias,
            new()
            {
                ["id"] = id.ToString("D"),
                ["name"] = "Test reader",
                ["mail"] = "reader@example.test",
                ["createdAt"] = 100L,
                ["updatedAt"] = 200L,
            }
        );
        var executor = new GraphTestExecutor(Enumerable.Repeat(row, count).ToArray());
        var source = new GraphClient(executor).Match<User>("u");
        Func<CancellationToken, Task<User?>> read = related
            ? source.Outgoing<TestRelationship, User>("target").SingleOrDefaultAsync
            : source.SingleOrDefaultAsync;
        using var cancellation = new CancellationTokenSource();

        if (count == 2)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => read(cancellation.Token));
        }
        else
        {
            User? result = await read(cancellation.Token);
            if (count == 0)
            {
                Assert.Null(result);
            }
            else
            {
                Assert.NotNull(result);
                Assert.Equal(id, result.Id);
                Assert.Equal("Test reader", result.Name);
                Assert.Equal("reader@example.test", result.Mail);
                Assert.Equal(100L, result.CreatedAt);
                Assert.Equal(200L, result.UpdatedAt);
            }
        }

        Assert.EndsWith($"RETURN {alias} LIMIT 2", Assert.Single(executor.Commands).Text);
        Assert.Equal(cancellation.Token, executor.LastToken);
    }

    [Fact]
    public async Task SingleOrDefaultKeepsAnExplicitLowerLimit()
    {
        var executor = new GraphTestExecutor();
        var source = new GraphClient(executor).Match<User>("u");

        Assert.Null(
            await source.Outgoing<TestRelationship, User>("target").Limit(1).SingleOrDefaultAsync()
        );
        Assert.Null(await source.Limit(0).SingleOrDefaultAsync());

        Assert.EndsWith("RETURN target LIMIT 1", executor.Commands[0].Text);
        Assert.EndsWith("RETURN u LIMIT 0", executor.Commands[1].Text);
    }
}
