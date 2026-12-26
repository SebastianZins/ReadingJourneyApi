using Neo4j.Driver;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Models.Memgraph.Relationships;
using Entry = System.Tuple<
    ReadingJourneyApi.Models.Memgraph.Nodes.LibraryItem,
    ReadingJourneyApi.Models.Memgraph.Relationships.HasInLibrary
>;

namespace ReadingJourneyApi.Repositories.Memgraph;

public sealed class LibraryRepository : ILibraryRepository
{
    private readonly GraphClient client;

    public LibraryRepository(IGraphExecutor db)
    {
        client = new(db);
    }

    /// <inheritdoc/>
    public async Task<List<Entry>> GetLibraryItemsAsync(
        CancellationToken ct,
        Guid userId,
        List<string>? ids = null,
        bool orderAscending = true,
        int skip = 0,
        int limit = 20,
        string? search = null
    )
    {
        CypherQuery<IRecord> query = client
            .Cypher.WithParam("userId", userId)
            .Match($"(u:User)-[rel:{GraphMapping.Edge<HasInLibrary>()}]->(item:LibraryItem)")
            .Where("u.id = $userId");
        if (ids != null)
            query = query.AndWhere("item.bookId IN $ids").WithParam("ids", ids.ToArray());
        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query
                .AndWhere(
                    "(toLower(coalesce(item.title, '')) CONTAINS toLower($search)"
                        + " OR toLower(coalesce(item.subtitle, '')) CONTAINS toLower($search)"
                        + " OR any(entry IN coalesce(item.authors, []) WHERE toLower(entry) CONTAINS toLower($search)))"
                )
                .WithParam("search", search.Trim());
        }

        return await query
            .Return("item, properties(rel) AS userData", row =>
                Tuple.Create(row.Read<LibraryItem>("item"), row.Read<HasInLibrary>("userData"))
            )
            .OrderBy(
                orderAscending
                    ? "rel.createdAt ASC, item.bookId ASC"
                    : "rel.createdAt DESC, item.bookId ASC"
            )
            .Skip(skip)
            .Limit(limit)
            .ToListAsync(ct);
    }

    /// <inheritdoc/>
    public async Task<Entry?> GetLibraryItemAsync(string id, Guid userId, CancellationToken ct)
    {
        return await client
            .Cypher.WithParam("userId", userId)
            .Match($"(u:User)-[rel:{GraphMapping.Edge<HasInLibrary>()}]->(item:LibraryItem)")
            .Where("u.id = $userId")
            .AndWhere("item.bookId = $bookId")
            .WithParam("bookId", id)
            .Return("item, properties(rel) AS userData", row =>
                Tuple.Create(row.Read<LibraryItem>("item"), row.Read<HasInLibrary>("userData"))
            )
            .Limit(2)
            .SingleOrDefaultAsync(ct);
    }

    /// <inheritdoc/>
    public async Task AddToLibraryAsync(
        LibraryItem item,
        HasInLibrary userData,
        Guid userId,
        CancellationToken ct
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(item.BookId);
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var book = GraphMapping.Properties(item);
        book["createdAt"] = book["updatedAt"] = now;
        var data = GraphMapping.Properties(userData);
        data.Remove("id");
        data.Remove("createdAt");
        data["updatedAt"] = now;

        // Only the membership belongs to this user. Keep shared metadata on subsequent PUTs.
        CypherQuery<long?> query = client
            .Cypher.WithParam("userId", userId)
            .Match("(u:User {id: $userId})")
            .Merge("(item:LibraryItem {bookId: $bookId})")
            .OnCreateSet("item = $book")
            .Merge($"(u)-[rel:{GraphMapping.Edge<HasInLibrary>()}]->(item)")
            .With(
                "rel, coalesce(rel.id, $relId) AS relId, coalesce(rel.createdAt, $now) AS createdAt"
            )
            .Set("rel = $data")
            .Set("rel.id = relId, rel.createdAt = createdAt")
            .Return<long?>("createdAt")
            .WithParams(
                new
                {
                    bookId = item.BookId,
                    book,
                    relId = userData.Id,
                    now,
                    data,
                }
            );

        long? createdAt;
        try
        {
            createdAt = await query.SingleOrDefaultAsync(ct);
        }
        catch (Neo4jException ex)
            when (ex.Message.StartsWith(
                    "Unable to commit due to unique constraint violation on :LibraryItem(bookId)",
                    StringComparison.OrdinalIgnoreCase
                )
            )
        {
            // A concurrent reader created this book first. MERGE now finds the committed node.
            createdAt = await query.SingleOrDefaultAsync(ct);
        }

        userData.CreatedAt = createdAt ?? throw new KeyNotFoundException("Library owner not found");
        userData.UpdatedAt = now;
    }

    /// <inheritdoc/>
    public async Task RemoveFromLibraryAsync(string id, Guid userId, CancellationToken ct)
    {
        await client
            .Cypher.WithParam("userId", userId)
            .Match($"(u:User)-[rel:{GraphMapping.Edge<HasInLibrary>()}]->(item:LibraryItem)")
            .Where("u.id = $userId")
            .AndWhere("item.bookId = $bookId")
            .WithParam("bookId", id)
            .Delete("rel")
            .ExecuteWithoutResultsAsync(ct);
    }

    /// <inheritdoc/>
    public async Task RemoveAllFromUserLibraryAsync(Guid userId, CancellationToken ct)
    {
        await client
            .Cypher.WithParam("userId", userId)
            .Match($"(u:User)-[rel:{GraphMapping.Edge<HasInLibrary>()}]->(item:LibraryItem)")
            .Where("u.id = $userId")
            .Delete("rel")
            .ExecuteWithoutResultsAsync(ct);
    }

    /// <inheritdoc/>
    public async Task HideFromLibraryAsync(string id, Guid userId, CancellationToken ct)
    {
        await client
            .Cypher.WithParam("userId", userId)
            .Match($"(u:User)-[rel:{GraphMapping.Edge<HasInLibrary>()}]->(item:LibraryItem)")
            .Where("u.id = $userId")
            .AndWhere("item.bookId = $bookId")
            .WithParam("bookId", id)
            .Set("rel.isHidden = $value, rel.updatedAt = $now")
            .WithParams(new { value = true, now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() })
            .ExecuteWithoutResultsAsync(ct);
    }

    /// <inheritdoc/>
    public async Task ShowInLibraryAsync(string id, Guid userId, CancellationToken ct)
    {
        await client
            .Cypher.WithParam("userId", userId)
            .Match($"(u:User)-[rel:{GraphMapping.Edge<HasInLibrary>()}]->(item:LibraryItem)")
            .Where("u.id = $userId")
            .AndWhere("item.bookId = $bookId")
            .WithParam("bookId", id)
            .Set("rel.isHidden = $value, rel.updatedAt = $now")
            .WithParams(new { value = false, now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() })
            .ExecuteWithoutResultsAsync(ct);
    }

    /// <inheritdoc/>
    public async Task UpdateCommentAsync(
        string id,
        Guid userId,
        string comment,
        CancellationToken ct
    )
    {
        await client
            .Cypher.WithParam("userId", userId)
            .Match($"(u:User)-[rel:{GraphMapping.Edge<HasInLibrary>()}]->(item:LibraryItem)")
            .Where("u.id = $userId")
            .AndWhere("item.bookId = $bookId")
            .WithParam("bookId", id)
            .Set("rel.comment = $value, rel.updatedAt = $now")
            .WithParams(
                new { value = comment, now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }
            )
            .ExecuteWithoutResultsAsync(ct);
    }

    /// <inheritdoc/>
    public async Task UpdateRatingAsync(string id, Guid userId, int? rating, CancellationToken ct)
    {
        if (rating is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(rating), "Rating must be between 1 and 5");
        }

        await client
            .Cypher.WithParam("userId", userId)
            .Match($"(u:User)-[rel:{GraphMapping.Edge<HasInLibrary>()}]->(item:LibraryItem)")
            .Where("u.id = $userId")
            .AndWhere("item.bookId = $bookId")
            .WithParam("bookId", id)
            .Set("rel.rating = $value, rel.updatedAt = $now")
            .WithParams(
                new { value = rating, now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }
            )
            .ExecuteWithoutResultsAsync(ct);
    }

    /// <inheritdoc/>
    public async Task<HasInLibrary?> GetUserDataByBookIdAsync(
        string id,
        Guid userId,
        CancellationToken ct
    )
    {
        HasInLibrary? userData = await client
            .Cypher.Match($"(u:User)-[rel:{GraphMapping.Edge<HasInLibrary>()}]->(item:LibraryItem)")
            .Where("u.id = $userId")
            .WithParam("userId", userId)
            .AndWhere("item.bookId = $id")
            .WithParam("id", id)
            .Return("properties(rel) AS userData", rel => rel.Read<HasInLibrary>("userData"))
            .SingleOrDefaultAsync(ct);

        return userData;
    }

    /// <inheritdoc/>
    public async Task<List<Tuple<string, HasInLibrary>>> GetUserDataByBookIdsAsync(
        List<string> ids,
        Guid userId,
        CancellationToken ct
    )
    {
        List<Tuple<string, HasInLibrary>> userDatas = await client
            .Cypher.Match($"(u:User)-[rel:{GraphMapping.Edge<HasInLibrary>()}]->(item:LibraryItem)")
            .Where("u.id = $userId")
            .WithParam("userId", userId)
            .AndWhere("item.bookId IN $ids")
            .WithParam("ids", ids.ToArray())
            .Return("item, properties(rel) AS userData", row =>
                Tuple.Create(
                    row.Read<LibraryItem>("item").BookId,
                    row.Read<HasInLibrary>("userData")
                )
            )
            .ToListAsync(ct);

        return userDatas;
    }
}
