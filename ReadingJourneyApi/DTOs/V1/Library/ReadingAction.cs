using ReadingJourneyApi.Enums;

namespace ReadingJourneyApi.DTOs.V1.Library;

public sealed record ReadingAction(
    string Action,
    string BookId,
    Guid? SessionId = null,
    long? Version = null,
    int? Pages = null,
    long? Start = null,
    long? End = null,
    EReadingStatus? Status = null,
    bool NewCycle = false,
    bool? ExcludeFromStatistics = null
);
