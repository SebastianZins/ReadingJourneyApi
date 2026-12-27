using ReadingJourneyApi.Enums;

namespace ReadingJourneyApi.DTOs.V1.Library;

public sealed record GetLibraryItemsQueryDto(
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
