using ReadingJourneyApi.Enums;

namespace ReadingJourneyApi.DTOs.V1.Library;

/// <summary>A library entry with its provider book ID, reading progress and reading status.</summary>
public sealed record LibraryItemDto(
    // Book Data
    Guid? Id,
    long? CreatedAt,
    long? UpdatedAt,
    string BookId,
    int TotalPages,
    string Title,
    string? Subtitle,
    List<string>? Authors,
    string? Publisher,
    string? PublishedDate,
    List<string>? Categories,
    // User Data
    int? ReadPages,
    long? Started,
    long? Finished,
    long? TotalReadingTime,
    string? Comment,
    int? Rating,
    EReadingStatus? Status,
    bool? IsHidden
);
