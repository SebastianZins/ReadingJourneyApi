using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Models.Memgraph.Nodes;

namespace ReadingJourneyApi.Mappings;

public static class LibraryItemMapping
{
    /// <summary>Maps a library entry, including its reading status, to the HTTP representation.</summary>
    public static LibraryItemDto ToDto(this LibraryItem book)
    {
        return new(
            book.Id,
            book.CreatedAt,
            book.UpdatedAt,
            book.BookId,
            book.IsHidden,
            book.TotalPages,
            book.ReadPages,
            book.Started,
            book.Finished,
            book.TotalReadingTime,
            book.Comment,
            book.Rating,
            book.Title,
            book.Subtitle,
            book.Authors,
            book.Publisher,
            book.PublishedDate,
            book.Categories,
            book.Status
        );
    }

    /// <summary>Maps the HTTP representation, including its reading status, to a graph node.</summary>
    public static LibraryItem FromDto(this LibraryItemDto book)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return new LibraryItem(
            book.Id ?? Guid.CreateVersion7(),
            book.CreatedAt ?? now,
            book.UpdatedAt ?? now,
            book.BookId,
            book.IsHidden ?? false,
            book.TotalPages,
            book.ReadPages ?? 0,
            book.Started == null && book.Status == EReadingStatus.READING ? now : null,
            book.Finished,
            book.TotalReadingTime,
            book.Comment ?? string.Empty,
            book.Rating,
            book.Title,
            book.Subtitle,
            book.Authors ?? new List<string>(),
            book.Publisher,
            book.PublishedDate,
            book.Categories ?? new List<string>(),
            book.Status ?? EReadingStatus.UNREAD
        );
    }
}
