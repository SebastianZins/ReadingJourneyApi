namespace ReadingJourneyApi.DTOs.V1.Library;

/// <summary>
/// A reading session linked to an internal library item by <c>BookId</c>.
/// An update must send the last observed <c>UpdatedAt</c> value.
/// </summary>
public sealed record ReadingSessionDto(
    Guid Id,
    long CreatedAt,
    long UpdatedAt,
    string BookId,
    Guid UserId,
    long SessionStart,
    int SessionStartPage,
    long? SessionEnd,
    int? SessionEndPage,
    bool IsPaused
);
