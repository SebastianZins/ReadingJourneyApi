namespace ReadingJourneyApi.DTOs.V1.BookSearch;

public sealed record BookSearchItemDto(
    string Id,
    string? Kind,
    string? GoogleId,
    string? GoogleEtag,
    string? Title,
    string? Subtitle,
    List<string>? Authors,
    string? Publisher,
    string? PublishedDate,
    string? Description,
    string? ISBN10,
    string? ISBN13,
    int? PageCount,
    string? PrintType,
    List<string>? Categories,
    string? MaturityRating,
    string? SmallThumbnail,
    string? Thumbnail,
    string? Language
);
