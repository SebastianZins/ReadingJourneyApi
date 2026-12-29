using Neo4j.Driver;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Enums;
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

    private static readonly Dictionary<string, string> SortingOptionsMap = new()
    {
        ["title"] = "item.title",
        ["createdAt"] = "rel.createdAt",
        ["updatedAt"] = "rel.updatedAt",
    };

    // GraphMapping used the .NET camel-case names isbN10/isbN13 for existing books.
    private static string IsbnMatch(string parameter) =>
        $"(replace(replace(coalesce(item.isbN13, item.isbn13, ''), '-', ''), ' ', '') = ${parameter}"
        + $" OR toUpper(replace(replace(coalesce(item.isbN10, item.isbn10, ''), '-', ''), ' ', '')) = ${parameter})";

    private static string CompactIsbn(string value) =>
        value.Trim().Replace("-", "").Replace(" ", "").ToUpperInvariant();

    /// <inheritdoc/>
    public async Task<List<Entry>> GetLibraryItemsAsync(
        CancellationToken ct,
        Guid userId,
        string? orderBy,
        bool orderAscending,
        List<string>? ids,
        string? search,
        string? language,
        string? title,
        string? author,
        string? publisher,
        string? subject,
        string? isbn,
        string? issn,
        EReadingStatus? status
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
            string code = CompactIsbn(search);
            bool bookCode = code.Length == 13 && code.All(char.IsAsciiDigit)
                && (code.StartsWith("978", StringComparison.Ordinal) || code.StartsWith("979", StringComparison.Ordinal));
            string isbnClause = bookCode ? " OR " + IsbnMatch("searchIsbn") : "";
            if (bookCode)
                query = query.WithParam("searchIsbn", code);
            query = query
                .AndWhere(
                    "(toLower(coalesce(item.title, '')) CONTAINS toLower($search)"
                        + " OR toLower(coalesce(item.subtitle, '')) CONTAINS toLower($search)"
                        + " OR any(entry IN coalesce(item.authors, []) WHERE toLower(entry) CONTAINS toLower($search))"
                        + isbnClause + ")"
                )
                .WithParam("search", search.Trim());
        }
        if (!string.IsNullOrWhiteSpace(language))
        {
            query = query
                .AndWhere("toLower(coalesce(item.language, '')) CONTAINS toLower($language)")
                .WithParam("language", language.Trim());
        }
        if (!string.IsNullOrWhiteSpace(title))
        {
            query = query
                .AndWhere("toLower(coalesce(item.title, '')) CONTAINS toLower($title)")
                .WithParam("title", title.Trim());
        }
        if (!string.IsNullOrWhiteSpace(author))
        {
            query = query
                .AndWhere("any(entry IN coalesce(item.authors, []) WHERE toLower(entry) CONTAINS toLower($author))")
                .WithParam("author", author.Trim());
        }
        if (!string.IsNullOrWhiteSpace(publisher))
        {
            query = query
                .AndWhere("toLower(coalesce(item.publisher, '')) CONTAINS toLower($publisher)")
                .WithParam("publisher", publisher.Trim());
        }
        if (!string.IsNullOrWhiteSpace(subject))
        {
            query = query
                .AndWhere("any(entry IN coalesce(item.categories, []) WHERE toLower(entry) CONTAINS toLower($subject))")
                .WithParam("subject", subject.Trim());
        }
        if (!string.IsNullOrWhiteSpace(isbn))
        {
            query = query
                .AndWhere(IsbnMatch("isbn"))
                .WithParam("isbn", CompactIsbn(isbn));
        }
        if (!string.IsNullOrWhiteSpace(issn))
        {
            query = query
                .AndWhere("toLower(coalesce(item.issn, '')) CONTAINS toLower($issn)")
                .WithParam("issn", issn.Trim());
        }
        if (status != null)
        {
            query = query
                .AndWhere("rel.status = $status")
                .WithParam("status", status.ToString());
        }

        CypherQuery<Entry> entries = query
            .Return("item, properties(rel) AS userData", row =>
                Tuple.Create(row.Read<LibraryItem>("item"), row.Read<HasInLibrary>("userData"))
            );
        if (orderBy != null)
        {
            string field = SortingOptionsMap.GetValueOrDefault(orderBy, "rel.createdAt");
            string direction = orderAscending ? "ASC" : "DESC";
            entries = entries.OrderBy($"{field} {direction}, item.bookId ASC");
        }
        return await entries.ToListAsync(ct);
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
            .With("item")
            .OptionalMatch("(:User)-[remaining:HAS_IN_LIBRARY]->(item)")
            .With("item, count(remaining) AS readers")
            .Where("readers = 0")
            .Delete("item")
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
            .With("item")
            .OptionalMatch("(:User)-[remaining:HAS_IN_LIBRARY]->(item)")
            .With("item, count(remaining) AS readers")
            .Where("readers = 0")
            .Delete("item")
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
