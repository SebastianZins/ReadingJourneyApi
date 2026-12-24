namespace ReadingJourneyApi.DTOs.V1.Library;

public sealed record GetLibraryItemsQueryDto(
    List<string>? ids = null,
    bool orderAscending = true,
    string orderBy = "createdAt",
    int skip = 0,
    int limit = 20,
    string? search = null
);
