using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Interfaces.Repositories;

/// <summary>Provides MongoDB CRUD for a user's reading sessions.</summary>
public interface IReadingSessionRepository : IMongoRepository<ReadingSession>
{
    /// <summary>Returns the last reading timestamp per book for this reader.</summary>
    Task<Dictionary<string, long>> LastReadByBookAsync(Guid userId, CancellationToken ct);

    /// <summary>Reads an ordered page owned by the user. An open session has no end timestamp, and the paused filter selects only open, paused sessions.</summary>
    Task<List<ReadingSession>> GetSessionsAsync(
        CancellationToken ct,
        Guid userId,
        string? bookId,
        string orderBy,
        bool orderAscending,
        int skip,
        int limit,
        bool onlyRunning,
        bool onlyPaused
    );

    /// <summary>Reads the session only when its ID and owner match.</summary>
    Task<ReadingSession?> GetSessionAsync(CancellationToken ct, Guid userId, Guid sessionId);

    /// <summary>Deletes one session with the specified ID and owner.</summary>
    Task DeleteSessionAsync(CancellationToken ct, Guid userId, Guid sessionId);

    /// <summary>Deletes sessions of the specified owner and provider book ID.</summary>
    Task DeleteAllBookSessionsAsync(CancellationToken ct, Guid userId, string bookId);

    /// <summary>Deletes all reading sessions owned by the specified user.</summary>
    Task DeleteAllUserSessionsAsync(CancellationToken ct, Guid userId);

    /// <summary>Updates progress when the owner, session ID and version match. Returns true if the update was applied.</summary>
    Task<bool> UpdateSessionAsync(CancellationToken ct, Guid userId, ReadingSession session);
}
