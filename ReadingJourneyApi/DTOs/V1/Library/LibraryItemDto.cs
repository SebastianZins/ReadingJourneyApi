using ReadingJourneyApi.Enums;

namespace ReadingJourneyApi.DTOs.V1.Library;

/// <summary>A library entry with its provider book ID, reading progress and reading status.</summary>
public sealed record LibraryItemDto(
    Guid? Id,
    long? CreatedAt,
    long? UpdatedAt,
    string BookId,
    bool? IsHidden,
    int TotalPages,
    int? ReadPages,
    long? Started,
    long? Finished,
    long? TotalReadingTime,
    string? Comment,
    int? Rating,
    string Title,
    string? Subtitle,
    List<string>? Authors,
    string? Publisher,
    string? PublishedDate,
    List<string>? Categories,
    EReadingStatus? Status
);
