using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Models.Memgraph.Relationships;

namespace ReadingJourneyApi.Interfaces.Repositories;

public interface ILibraryRepository
{
    /// <summary>Lists all entries owned by the user, ordered by the date added, with optional IDs, search and paging.</summary>
    Task<List<Tuple<LibraryItem, HasInLibrary>>> GetLibraryItemsAsync(
        CancellationToken ct,
        Guid userId,
        string orderBy = "createdAt",
        bool orderAscending = true,
        List<string>? ids = null,
        string? search = null,
        string? language = null,
        string? title = null,
        string? author = null,
        string? publisher = null,
        string? subject = null,
        string? isbn = null,
        string? issn = null,
        EReadingStatus? status = null
    );

    /// <summary>Finds the user's entry by provider book ID or returns null.</summary>
    Task<Tuple<LibraryItem, HasInLibrary>?> GetLibraryItemAsync(
        string id,
        Guid userId,
        CancellationToken ct
    );

    /// <summary>Creates or replaces the entry and its ownership relationship in one graph transaction.</summary>
    Task AddToLibraryAsync(
        LibraryItem item,
        HasInLibrary userData,
        Guid userId,
        CancellationToken ct
    );

    /// <summary>Permanently deletes the user's entries matching this provider book ID.</summary>
    Task RemoveFromLibraryAsync(string id, Guid userId, CancellationToken ct);

    /// <summary>Permanently deletes all entries owned by the user, including hidden entries.</summary>
    Task RemoveAllFromUserLibraryAsync(Guid userId, CancellationToken ct);

    /// <summary>Marks the entry as hidden while retaining it for statistics.</summary>
    Task HideFromLibraryAsync(string id, Guid userId, CancellationToken ct);

    /// <summary>Makes a hidden entry visible again.</summary>
    Task ShowInLibraryAsync(string id, Guid userId, CancellationToken ct);

    /// <summary>Replaces the user's comment on the entry.</summary>
    Task UpdateCommentAsync(string id, Guid userId, string comment, CancellationToken ct);

    /// <summary>Sets a rating from 1 through 5, or clears it when given null.</summary>
    Task UpdateRatingAsync(string id, Guid userId, int? rating, CancellationToken ct);

    /// <summary>
    /// Loads reading data of specified book for a user
    /// </summary>
    Task<HasInLibrary?> GetUserDataByBookIdAsync(string id, Guid userId, CancellationToken ct);

    /// <summary>
    /// Loads reading data of specified books for a user
    /// </summary>
    Task<List<Tuple<string, HasInLibrary>>> GetUserDataByBookIdsAsync(
        List<string> ids,
        Guid userId,
        CancellationToken ct
    );
}
