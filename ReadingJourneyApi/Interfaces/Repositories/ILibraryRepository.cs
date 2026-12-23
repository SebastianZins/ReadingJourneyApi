using ReadingJourneyApi.Models.Memgraph.Nodes;

namespace ReadingJourneyApi.Interfaces.Repositories;

public interface ILibraryRepository
{
    /// <summary>Lists all entries owned by the user, with optional text search and paging.</summary>
    Task<List<LibraryItem>> GetLibraryItemsAsync(
        CancellationToken ct,
        Guid userId,
        bool orderAscending = true,
        string orderBy = "createdAt",
        int skip = 0,
        int limit = 20,
        string? search = null
    );

    /// <summary>Lists the user's entries by internal item ID, with optional text search and paging.</summary>
    Task<List<LibraryItem>> GetLibraryItemsByIdsAsync(
        CancellationToken ct,
        List<Guid> ids,
        Guid userId,
        bool orderAscending = true,
        string orderBy = "createdAt",
        int skip = 0,
        int limit = 20,
        string? search = null
    );

    /// <summary>Lists the user's entries by provider book ID, with optional text search and paging.</summary>
    Task<List<LibraryItem>> GetLibraryItemsByBookIdsAsync(
        List<string> bookIds,
        Guid userId,
        CancellationToken ct,
        bool orderAscending = true,
        string orderBy = "createdAt",
        int skip = 0,
        int limit = 20,
        string? search = null
    );

    /// <summary>Finds the user's entry by internal item ID or returns null.</summary>
    Task<LibraryItem?> GetLibraryItemByIdAsync(Guid id, Guid userId, CancellationToken ct);

    /// <summary>Finds the user's entry by provider book ID or returns null.</summary>
    Task<LibraryItem?> GetLibraryItemByBookIdAsync(
        string bookId,
        Guid userId,
        CancellationToken ct
    );

    /// <summary>Creates or replaces the entry and its ownership relationship in one graph transaction.</summary>
    Task AddToLibraryAsync(LibraryItem item, Guid userId, CancellationToken ct);

    /// <summary>Permanently deletes the user's entry with this internal item ID.</summary>
    Task RemoveFromLibraryByIdAsync(Guid id, Guid userId, CancellationToken ct);

    /// <summary>Permanently deletes the user's entries with this provider book ID.</summary>
    Task RemoveFromLibraryByBookIdAsync(string bookId, Guid userId, CancellationToken ct);

    /// <summary>Permanently deletes all entries owned by the user, including hidden entries.</summary>
    Task RemoveAllFromUserLibraryAsync(Guid userId, CancellationToken ct);

    /// <summary>Marks the entry as hidden while retaining it for statistics.</summary>
    Task HideFromLibraryAsync(Guid id, Guid userId, CancellationToken ct);

    /// <summary>Makes a hidden entry visible again.</summary>
    Task ShowInLibraryAsync(Guid id, Guid userId, CancellationToken ct);

    /// <summary>Replaces the user's comment on the entry.</summary>
    Task UpdateCommentAsync(Guid id, Guid userId, string comment, CancellationToken ct);

    /// <summary>Sets a rating from 1 through 5, or clears it when given null.</summary>
    Task UpdateRatingAsync(Guid id, Guid userId, int? rating, CancellationToken ct);
}
