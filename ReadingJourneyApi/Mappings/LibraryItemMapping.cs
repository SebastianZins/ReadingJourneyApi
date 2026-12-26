using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Models.Memgraph.Relationships;

namespace ReadingJourneyApi.Mappings;

public static class LibraryItemMapping
{
    /// <summary>Maps a library entry, including its reading status, to the HTTP representation.</summary>
    public static LibraryItemDto ToDto(this LibraryItem book, HasInLibrary rel)
    {
        return new(
            // Book Data
            book.Id,
            rel.CreatedAt,
            rel.UpdatedAt,
            book.BookId,
            book.TotalPages,
            book.Title,
            book.Subtitle,
            book.Authors,
            book.Publisher,
            book.PublishedDate,
            book.Categories,
            // User Data
            rel.ReadPages,
            rel.Started,
            rel.Finished,
            rel.TotalReadingTime,
            rel.Comment,
            rel.Rating,
            rel.Status,
            rel.IsHidden
        );
    }

    /// <summary>Extracts book metadata.</summary>
    public static LibraryItem NodeFromDto(this LibraryItemDto book)
    {
        return new LibraryItem(
            book.BookId,
            book.TotalPages,
            book.Title,
            book.Subtitle,
            book.Authors ?? new List<string>(),
            book.Publisher,
            book.PublishedDate,
            book.Categories ?? new List<string>()
        );
    }

    /// <summary>Extracts the user's library data.</summary>
    public static HasInLibrary RelFromDto(this LibraryItemDto book)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return new HasInLibrary(
            book.ReadPages ?? 0,
            book.Started ?? (book.Status == EReadingStatus.READING ? now : null),
            book.Finished,
            book.TotalReadingTime,
            book.Comment ?? string.Empty,
            book.Rating,
            book.Status ?? EReadingStatus.UNREAD
        )
        {
            IsHidden = book.IsHidden ?? false,
        };
    }
}
