using Neo4j.Driver;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Models.Memgraph.Relationships;
using ReadingJourneyApi.Repositories.Base;

namespace ReadingJourneyApi.Repositories.Memgraph;

public class LibraryRepository(IGraphExecutor db, TimeProvider clock)
    : MemgraphRepository<LibraryItem>(db, clock),
        ILibraryRepository
{
    /// <inheritdoc/>
    public async Task<List<LibraryItem>> GetLibraryItemsAsync(
        CancellationToken ct,
        Guid userId,
        bool orderAscending = true,
        string orderBy = "createdAt",
        int skip = 0,
        int limit = 20,
        string? search = null
    )
    {
        RelatedQuery<LibraryItem> query = Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item");

        if (!string.IsNullOrWhiteSpace(search))
        {
            query.WhereContains(
                search.Trim(),
                item => item.Authors,
                item => item.Title,
                item => item.Subtitle
            );
        }

        return await query
            .OrderBy(orderBy, descending: !orderAscending)
            .Skip(skip)
            .Limit(limit)
            .ToListAsync(ct);
    }

    /// <inheritdoc/>
    public async Task<List<LibraryItem>> GetLibraryItemsByIdsAsync(
        CancellationToken ct,
        List<Guid> ids,
        Guid userId,
        bool orderAscending = true,
        string orderBy = "createdAt",
        int skip = 0,
        int limit = 20,
        string? search = null
    )
    {
        RelatedQuery<LibraryItem> query = Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item")
            .WhereIn(item => item.Id, ids);

        if (!string.IsNullOrWhiteSpace(search))
        {
            query.WhereContains(
                search.Trim(),
                item => item.Authors,
                item => item.Title,
                item => item.Subtitle
            );
        }

        return await query
            .OrderBy(orderBy, descending: !orderAscending)
            .Skip(skip)
            .Limit(limit)
            .ToListAsync(ct);
    }

    /// <inheritdoc/>
    public async Task<List<LibraryItem>> GetLibraryItemsByBookIdsAsync(
        List<string> bookIds,
        Guid userId,
        CancellationToken ct,
        bool orderAscending = true,
        string orderBy = "createdAt",
        int skip = 0,
        int limit = 20,
        string? search = null
    )
    {
        RelatedQuery<LibraryItem> query = Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item")
            .WhereIn(item => item.BookId, bookIds);

        if (!string.IsNullOrWhiteSpace(search))
        {
            query.WhereContains(
                search.Trim(),
                item => item.Authors,
                item => item.Title,
                item => item.Subtitle
            );
        }

        return await query
            .OrderBy(orderBy, descending: !orderAscending)
            .Skip(skip)
            .Limit(limit)
            .ToListAsync(ct);
    }

    /// <inheritdoc/>
    public async Task<LibraryItem?> GetLibraryItemByIdAsync(
        Guid id,
        Guid userId,
        CancellationToken ct
    )
    {
        return await Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item")
            .Where(item => item.Id, id)
            .SingleOrDefaultAsync(ct);
    }

    /// <inheritdoc/>
    public async Task<LibraryItem?> GetLibraryItemByBookIdAsync(
        string bookId,
        Guid userId,
        CancellationToken ct
    )
    {
        return await Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item")
            .Where(item => item.BookId, bookId)
            .SingleOrDefaultAsync(ct);
    }

    /// <inheritdoc/>
    public async Task AddToLibraryAsync(LibraryItem item, Guid userId, CancellationToken ct)
    {
        await MergeRelated<User, HasInLibrary>(userId, item, ct);
    }

    /// <inheritdoc/>
    public async Task RemoveFromLibraryByIdAsync(Guid id, Guid userId, CancellationToken ct)
    {
        await Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item")
            .Where(item => item.Id, id)
            .DetachDelete()
            .ExecuteAsync(ct);
    }

    /// <inheritdoc/>
    public async Task RemoveFromLibraryByBookIdAsync(
        string bookId,
        Guid userId,
        CancellationToken ct
    )
    {
        await Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item")
            .Where(item => item.BookId, bookId)
            .DetachDelete()
            .ExecuteAsync(ct);
    }

    /// <inheritdoc/>
    public async Task RemoveAllFromUserLibraryAsync(Guid userId, CancellationToken ct)
    {
        await Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item")
            .DetachDelete()
            .ExecuteAsync(ct);
    }

    /// <inheritdoc/>
    public async Task HideFromLibraryAsync(Guid id, Guid userId, CancellationToken ct)
    {
        await Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item")
            .Where(item => item.Id, id)
            .Set(item => item.IsHidden, true, Now)
            .ExecuteAsync(ct);
    }

    /// <inheritdoc/>
    public async Task ShowInLibraryAsync(Guid id, Guid userId, CancellationToken ct)
    {
        await Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item")
            .Where(item => item.Id, id)
            .Set(item => item.IsHidden, false, Now)
            .ExecuteAsync(ct);
    }

    /// <inheritdoc/>
    public async Task UpdateCommentAsync(Guid id, Guid userId, string comment, CancellationToken ct)
    {
        await Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item")
            .Where(item => item.Id, id)
            .Set(item => item.Comment, comment, Now)
            .ExecuteAsync(ct);
    }

    /// <inheritdoc/>
    public async Task UpdateRatingAsync(Guid id, Guid userId, int? rating, CancellationToken ct)
    {
        if (rating is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(rating), "Rating must be between 1 and 5");
        }

        await Client
            .Match<User>("u")
            .Where(user => user.Id == userId)
            .Outgoing<HasInLibrary, LibraryItem>("item")
            .Where(item => item.Id, id)
            .Set(item => item.Rating, rating, Now)
            .ExecuteAsync(ct);
    }
}
