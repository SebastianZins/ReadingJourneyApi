namespace ReadingJourneyApi.DTOs.V1.Library;

public sealed record ReadingSessionDto(
    Guid Id,
    long CreatedAt,
    long UpdatedAt,
    Guid LibraryItemId,
    string BookId,
    long SessionStart,
    int SessionStartPage,
    long? SessionEnd,
    long? SessionEndPage,
    bool IsPaused
);
