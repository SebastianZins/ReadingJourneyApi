using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Models.Memgraph.Relationships;
using Xunit;
using static ReadingJourneyApi.Tests.GraphTestExecutor;

namespace ReadingJourneyApi.Tests;

public sealed class MemgraphQueryTests
{
    private sealed record Summary(string Title, int? Rating);

    [Fact]
    public async Task MapsMultipleColumnsAndBindsValuesAfterReturn()
    {
        var row = Row(new() { ["title"] = "Dune", ["rating"] = 4L });
        var db = new GraphTestExecutor(row);
        var userId = Guid.NewGuid();
        var result = await new GraphClient(db).Cypher
            .Match("(u:User)-[r:HAS_IN_LIBRARY]->(b:LibraryItem)")
            .Where("u.id = $userId")
            .AndWhere("b.title CONTAINS $term")
            .Return("b.title AS title, r.rating AS rating",
                record => new Summary(record.Read<string>("title"), record.Read<int?>("rating")))
            .WithParams(new { userId, term = "D'une" })
            .OrderBy("rating DESC, title")
            .Skip(1).Limit(5)
            .ResultsAsync;

        Assert.Equal(new Summary("Dune", 4), Assert.Single(result));
        var command = Assert.Single(db.Commands);
        Assert.Equal("MATCH (u:User)-[r:HAS_IN_LIBRARY]->(b:LibraryItem) WHERE u.id = $userId "
            + "AND b.title CONTAINS $term RETURN b.title AS title, r.rating AS rating "
            + "ORDER BY rating DESC, title SKIP 1 LIMIT 5", command.Text);
        Assert.Equal(userId.ToString(), command.Parameters["userId"]);
        Assert.Equal("D'une", command.Parameters["term"]);
        Assert.False(command.Write);
    }

    [Fact]
    public async Task ProjectsBookAndPersonalDataAsTypedTuple()
    {
        var row = LibraryRow(new() { ["bookId"] = "edition" }, new() { ["readPages"] = 42L });
        var db = new GraphTestExecutor(row);
        var entry = await new GraphClient(db).Cypher
            .Match("(u:User)-[rel:HAS_IN_LIBRARY]->(item:LibraryItem)")
            .Where("u.id = $userId AND item.bookId = $bookId")
            .With("item, properties(rel) AS userData")
            .Return((item, userData) => Tuple.Create(item.As<LibraryItem>(), userData.As<HasInLibrary>()))
            .WithParams(new { userId = Guid.NewGuid(), bookId = "edition" })
            .SingleAsync();

        Assert.Equal("edition", entry.Item1.BookId);
        Assert.Equal(42, entry.Item2.ReadPages);
        Assert.EndsWith("RETURN item, userData", Assert.Single(db.Commands).Text);
    }

    [Fact]
    public async Task MapsNodeAndOptionalValueIntoTuple()
    {
        var node = NodeRow("b", new() { ["title"] = "Dune" })["b"];
        var db = new GraphTestExecutor(Row(new() { ["b"] = node, ["r"] = null }));
        var result = await new GraphClient(db).Match("(b:LibraryItem)")
            .OptionalMatch("(u:User)-[r:HAS_IN_LIBRARY]->(b)")
            .Return("b, r").Select(row => (Book: row.Read<LibraryItem>("b"), Rating: row.Read<int?>("r")))
            .SingleAsync();
        Assert.Equal("Dune", result.Book.Title);
        Assert.Null(result.Rating);
    }

    [Fact]
    public async Task AllowsDifferentProjectionsFromOneQuery()
    {
        var db = new GraphTestExecutor(Row("total", 5L));
        var source = new GraphClient(db).Match("(b:LibraryItem)").With("count(b) AS total");
        Assert.Equal(5, await source.Return<int>("total").SingleAsync());
        Assert.Equal(5L, (await source.Return("total").SingleAsync())["total"]);
        Assert.Equal("MATCH (b:LibraryItem) WITH count(b) AS total", source.Build().Text);
    }

    [Fact]
    public async Task LambdaParametersSelectAliasesAndMapTheResultLocally()
    {
        var node = NodeRow("book", new() { ["title"] = "Dune" })["book"];
        var db = new GraphTestExecutor(Row(new() { ["book"] = node, ["readers"] = 7L }));
        var result = await new GraphClient(db).Cypher
            .Match("(u:User)-[:HAS_IN_LIBRARY]->(book:LibraryItem)")
            .With("book, count(u) AS readers")
            .Return((book, readers) => new
            {
                Title = book.As<LibraryItem>().Title,
                Count = readers.As<int>(),
            })
            .OrderBy("readers DESC")
            .SingleAsync();

        Assert.Equal("Dune", result.Title);
        Assert.Equal(7, result.Count);
        Assert.EndsWith("RETURN book, readers ORDER BY readers DESC", Assert.Single(db.Commands).Text);
    }

    [Fact]
    public async Task MapsCypherMapsAndChecksColumnCount()
    {
        var db = new GraphTestExecutor(Row("book", new Dictionary<string, object> { ["title"] = "Dune", ["rating"] = 5L }));
        var query = new GraphClient(db).Match("()-[r]->(b)").Return<Summary>("{title: b.title, rating: r.rating} AS book");
        Assert.Equal(new Summary("Dune", 5), await query.SingleAsync());
        var two = new GraphClient(new GraphTestExecutor(Row(new() { ["a"] = 1, ["b"] = 2 })));
        await Assert.ThrowsAsync<InvalidOperationException>(() => two.Cypher.Return<int>("a,b").SingleAsync());
    }

    [Fact]
    public async Task SupportsBulkWritesAndNestedValues()
    {
        var db = new GraphTestExecutor();
        var id = Guid.NewGuid();
        await new GraphClient(db).Cypher
            .Unwind("$rows AS row")
            .Merge("(b:LibraryItem {id: row.id})")
            .OnCreateSet("b.title = row.title")
            .OnMatchSet("b.updatedAt = $now")
            .WithParams(new { rows = new[] { new { id, title = "Dune" } } })
            .WithParams(new Dictionary<string, object> { ["now"] = 10L })
            .ExecuteWithoutResultsAsync();
        var command = Assert.Single(db.Commands);
        Assert.True(command.Write);
        var rows = Assert.IsType<object[]>(command.Parameters["rows"]);
        Assert.Equal(id.ToString(), Assert.IsType<Dictionary<string, object>>(Assert.Single(rows))["id"]);
        Assert.Equal(10L, command.Parameters["now"]);
        Assert.DoesNotContain("RETURN", command.Text);
    }

    [Fact]
    public void BranchesKeepSeparateParametersAndWriteModes()
    {
        var source = new GraphClient(new GraphTestExecutor()).Match("(u:User)").Where("u.id = $id");
        var first = source.WithParam("id", 1).Set("u.name = $name").WithParam("name", null);
        var second = source.WithParam("id", 2).Return<User>("u");
        Assert.True(first.Build().Write);
        Assert.Null(first.Build().Parameters["name"]);
        Assert.False(second.Build().Write);
        Assert.Equal(2, Assert.Single(second.Build().Parameters).Value);
        Assert.Empty(source.Build().Parameters);
        Assert.Throws<ArgumentException>(() => first.WithParam("id", 3));
        Assert.Throws<ArgumentException>(() => source.WithParam("bad name", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.Skip(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.Limit(-1));
    }

    [Fact]
    public async Task ArbitraryTextAndProceduresCanUseTheSameMapper()
    {
        var db = new GraphTestExecutor(Row("answer", 42L));
        var client = new GraphClient(db);
        var query = client.Raw("RETURN $value AS answer", write: false)
            .WithParam("value", 42).Select(row => row.Read<long>("answer"));
        Assert.Equal(42L, await query.SingleAsync());
        Assert.False(Assert.Single(db.Commands).Write);
        Assert.True(client.Raw("CREATE (:Example)").Build().Write);
        var call = client.Cypher.Call("example.run()", write: false).Yield("answer")
            .Raw("WITH DISTINCT answer", write: false).Return<int>("answer");
        Assert.Equal("CALL example.run() YIELD answer WITH DISTINCT answer RETURN answer", call.Build().Text);
        Assert.Equal(42, await call.SingleAsync());
    }

    [Fact]
    public async Task EmptyDuplicateAndCancelledQueries()
    {
        var row = NodeRow("b", new());
        var empty = new GraphClient(new GraphTestExecutor()).Match("(b)").Return<LibraryItem>("b");
        Assert.Null(await empty.SingleOrDefaultAsync());
        var duplicate = new GraphClient(new GraphTestExecutor(row, row)).Match("(b)").Return<LibraryItem>("b");
        await Assert.ThrowsAsync<InvalidOperationException>(() => duplicate.SingleOrDefaultAsync());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => empty.ToListAsync(new CancellationToken(true)));
    }
}
