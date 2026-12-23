namespace ReadingJourneyApi.DTOs.V1.Library;

public sealed record GetLibraryItemsQueryDto(
    List<Guid>? ids = null,
    List<string>? bookIds = null,
    bool orderAscending = true,
    string orderBy = "createdAt",
    int skip = 0,
    int limit = 20,
    string? search = null
);
