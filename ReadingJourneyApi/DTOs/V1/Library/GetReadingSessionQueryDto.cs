namespace ReadingJourneyApi.DTOs.V1.Library;

/// <summary>Filters and pages the authenticated user's reading sessions.</summary>
/// <param name="BookId">Optional provider book ID.</param>
/// <param name="OrderBy">MongoDB field to sort by.</param>
/// <param name="OrderAscending">Whether to sort in ascending order.</param>
/// <param name="Skip">Number of matching sessions to skip.</param>
/// <param name="Limit">Maximum number of sessions to return, clamped to 1 through 100.</param>
/// <param name="OnlyRunning">Restricts results to sessions without an end timestamp.</param>
public sealed record GetReadingSessionQueryDto(
    string? BookId = null,
    string OrderBy = "sessionStart",
    bool OrderAscending = false,
    int Skip = 0,
    int Limit = 20,
    bool OnlyRunning = false
);
