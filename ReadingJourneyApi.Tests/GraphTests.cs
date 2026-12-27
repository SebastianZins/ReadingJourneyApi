using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Repositories.Memgraph;
using Xunit;

namespace ReadingJourneyApi.Tests;

public sealed class GraphTests
{
    [Fact]
    public async Task BookIdIsRequiredBeforeWritingAndDuplicateMembershipsFailOnRead()
    {
        var row = GraphTestExecutor.LibraryRow(new() { ["bookId"] = "edition" });
        var db = new GraphTestExecutor(row, row);
        var repository = new LibraryRepository(db);
        var owner = Guid.NewGuid();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.AddToLibraryAsync(new() { BookId = " " }, new(), owner, default));
        Assert.Empty(db.Commands);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.GetLibraryItemAsync("edition", owner, default));
        Assert.Equal("edition", Assert.Single(db.Commands).Parameters["bookId"]);
    }

    /// <summary>Checks that list and text filters preserve ownership scope and bind values separately.</summary>
    [Fact]
    public async Task LibrarySearchBindsFiltersWithoutPaging()
    {
        var db = new GraphTestExecutor();
        ILibraryRepository repository = new LibraryRepository(db);
        Guid userId = Guid.NewGuid();
        const string bookId = "provider-id";
        const string search = "O'Connor";

        await repository.GetLibraryItemsAsync(
            default,
            userId,
            ids: [bookId],
            orderAscending: false,
            search: search
        );

        GraphCommand query = db.Commands[^1];
        Assert.False(query.Write);
        Assert.Contains("(u:User)-[rel:HAS_IN_LIBRARY]->(item:LibraryItem)", query.Text);
        Assert.Contains("WHERE u.id = $userId AND item.bookId IN $ids AND (", query.Text);
        Assert.Contains("coalesce(item.subtitle", query.Text);
        Assert.Contains("any(entry IN coalesce(item.authors, [])", query.Text);
        Assert.EndsWith("ORDER BY rel.createdAt DESC, item.bookId ASC", query.Text);
        Assert.DoesNotContain(search, query.Text);
        Assert.Equal(userId.ToString(), query.Parameters["userId"]);
        Assert.Equal(bookId, Assert.Single((string[])query.Parameters["ids"]));
        Assert.Equal(search, query.Parameters["search"]);

        await repository.GetLibraryItemsAsync(
            default,
            userId,
            ids: [bookId],
            search: " "
        );
        Assert.Contains("item.bookId IN $ids", db.Commands[^1].Text);
        Assert.DoesNotContain("CONTAINS", db.Commands[^1].Text);
    }

    /// <summary>Checks that point writes update only the requested fields.</summary>
    [Fact]
    public async Task LibraryVisibilityRatingAndCommentsAreUserScoped()
    {
        var db = new GraphTestExecutor();
        var repository = new LibraryRepository(db);
        Guid userId = Guid.NewGuid();
        const string bookId = "provider-id";

        await repository.HideFromLibraryAsync(bookId, userId, default);
        GraphCommand query = db.Commands[^1];
        Assert.True(query.Write);
        Assert.EndsWith(
            "WHERE u.id = $userId AND item.bookId = $bookId SET rel.isHidden = $value, rel.updatedAt = $now",
            query.Text
        );
        Assert.True(Assert.IsType<bool>(query.Parameters["value"]));
        Assert.Equal(bookId, query.Parameters["bookId"]);

        await repository.ShowInLibraryAsync(bookId, userId, default);
        Assert.False(Assert.IsType<bool>(db.Commands[^1].Parameters["value"]));

        await repository.UpdateCommentAsync(bookId, userId, "A reader's note", default);
        Assert.Contains("SET rel.comment = $value", db.Commands[^1].Text);
        Assert.Equal("A reader's note", db.Commands[^1].Parameters["value"]);

        await repository.UpdateRatingAsync(bookId, userId, null, default);
        Assert.Contains("SET rel.rating = $value", db.Commands[^1].Text);
        Assert.Null(db.Commands[^1].Parameters["value"]);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.UpdateRatingAsync(bookId, userId, 6, default)
        );
    }

    /// <summary>Checks that deleting a single item or all items always requires the user's relationship.</summary>
    [Fact]
    public async Task LibraryHardDeletesOnlyMatchOwnedItems()
    {
        var db = new GraphTestExecutor();
        var repository = new LibraryRepository(db);
        Guid userId = Guid.NewGuid();
        const string bookId = "provider-id";

        Assert.Null(await repository.GetLibraryItemAsync(bookId, userId, default));
        Assert.EndsWith("AND item.bookId = $bookId RETURN item, properties(rel) AS userData LIMIT 2", db.Commands[^1].Text);

        await repository.RemoveFromLibraryAsync(bookId, userId, default);
        Assert.EndsWith("AND item.bookId = $bookId DELETE rel WITH item OPTIONAL MATCH (:User)-[remaining:HAS_IN_LIBRARY]->(item) WITH item, count(remaining) AS readers WHERE readers = 0 DELETE item", db.Commands[^1].Text);
        Assert.Equal(userId.ToString(), db.Commands[^1].Parameters["userId"]);
        Assert.Equal(bookId, db.Commands[^1].Parameters["bookId"]);
        await repository.RemoveAllFromUserLibraryAsync(userId, default);
        Assert.Equal(
            "MATCH (u:User)-[rel:HAS_IN_LIBRARY]->(item:LibraryItem) WHERE u.id = $userId DELETE rel WITH item OPTIONAL MATCH (:User)-[remaining:HAS_IN_LIBRARY]->(item) WITH item, count(remaining) AS readers WHERE readers = 0 DELETE item",
            db.Commands[^1].Text
        );
        Assert.True(db.Commands[^1].Write);
    }

    /// <summary>Checks that the upsert uses one command and cannot create an orphan entry.</summary>
    [Fact]
    public async Task LibraryUpsertSharesTheBookAndReplacesOnlyTheOwnersData()
    {
        var db = new GraphTestExecutor();
        var repository = new LibraryRepository(db);
        var item = new LibraryItem
        {
            BookId = "provider-id",
            TotalPages = 250,
            Authors = ["An author"],
        };
        Guid owner = Guid.NewGuid();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            repository.AddToLibraryAsync(item, new() { IsHidden = true, Rating = 4 }, owner, default)
        );

        GraphCommand query = db.Commands[^1];
        Assert.True(query.Write);
        Assert.StartsWith("MATCH (u:User {id: $userId})", query.Text);
        Assert.Contains("MERGE (item:LibraryItem {bookId: $bookId})", query.Text);
        Assert.Contains("ON CREATE SET item = $book", query.Text);
        Assert.Contains("MERGE (u)-[rel:HAS_IN_LIBRARY]->(item)", query.Text);
        Assert.Contains("coalesce(rel.createdAt, $now)", query.Text);
        Assert.Contains("coalesce(rel.id, $relId)", query.Text);
        Assert.Contains("SET rel = $data", query.Text);
        var book = Assert.IsType<Dictionary<string, object>>(query.Parameters["book"]);
        Assert.Equal(item.Id.ToString(), book["id"]);
        Assert.Equal(item.BookId, query.Parameters["bookId"]);
        Assert.Equal(item.Authors, book["authors"]);
        Assert.DoesNotContain("isHidden", book.Keys);
        var data = Assert.IsType<Dictionary<string, object>>(query.Parameters["data"]);
        Assert.Equal(true, data["isHidden"]);
        Assert.Equal(4, data["rating"]);
        Assert.DoesNotContain("name", data.Keys);
        Assert.DoesNotContain("bookId", data.Keys);
    }

    [Fact]
    public async Task RepeatedAddsUseOnlyBookIdAndTheTwoEndpointsAsMergeKeys()
    {
        var db = new GraphTestExecutor(GraphTestExecutor.Row("createdAt", 123L));
        var repository = new LibraryRepository(db);
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        foreach (var reader in new[] { owner, owner, other })
        {
            await repository.AddToLibraryAsync(
                new() { BookId = "edition" }, new() { Comment = reader.ToString() }, reader, default);
        }

        Assert.Equal([owner.ToString(), owner.ToString(), other.ToString()],
            db.Commands.Select(command => (string)command.Parameters["userId"]));
        Assert.All(db.Commands, command =>
        {
            Assert.Equal("edition", command.Parameters["bookId"]);
            Assert.Contains("MERGE (item:LibraryItem {bookId: $bookId})", command.Text);
            Assert.Contains("MERGE (u)-[rel:HAS_IN_LIBRARY]->(item)", command.Text);
            Assert.Equal(command.Parameters["userId"],
                Assert.IsType<Dictionary<string, object>>(command.Parameters["data"])["comment"]);
        });
    }

    [Theory]
    [InlineData("createdAt", true, "rel.createdAt ASC")]
    [InlineData("updatedAt", false, "rel.updatedAt DESC")]
    [InlineData("title", true, "item.title ASC")]
    [InlineData("unknown", false, "rel.createdAt DESC")]
    public async Task SortsLibraryByAllowedField(string field, bool ascending, string expected)
    {
        GraphTestExecutor db = new();
        ILibraryRepository repository = new LibraryRepository(db);

        await repository.GetLibraryItemsAsync(default, Guid.NewGuid(), field, ascending);

        Assert.EndsWith(
            $"ORDER BY {expected}, item.bookId ASC",
            Assert.Single(db.Commands).Text
        );
    }
}
