using ReadingJourneyApi.DTOs.V1.BookData;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Models.Memgraph.Relationships;

namespace ReadingJourneyApi.Mappings;

public static class LibraryItemMapping
{
    /// <summary>Maps a library entry, including its reading status, to the HTTP representation.</summary>
    public static BookLibraryDataDto ToDto(this LibraryItem book, HasInLibrary rel)
    {
        return new(
            rel.CreatedAt,
            rel.UpdatedAt,
            // Book Data
            book.BookId,
            book.TotalPages,
            book.Title,
            book.Subtitle,
            book.Authors,
            book.Publisher,
            book.PublishedDate,
            book.Description,
            book.ISBN10,
            book.ISBN13,
            book.Categories,
            ThumbnailUrl.Normalize(book.SmallThumbnail),
            ThumbnailUrl.Normalize(book.Thumbnail),
            book.Language,
            book.MaturityRating,
            // User Data
            rel.ReadPages,
            rel.Started,
            rel.Finished,
            rel.TotalReadingTime,
            rel.Comment,
            rel.Rating,
            rel.Status,
            rel.IsHidden,
            book.Issn
        );
    }

    /// <summary>Extracts book metadata.</summary>
    public static LibraryItem NodeFromDto(this BookLibraryDataDto book)
    {
        return new LibraryItem(
            book.Id,
            book.TotalPages,
            book.Title,
            book.Subtitle,
            book.Authors,
            book.Publisher,
            book.PublishedDate,
            book.Description,
            book.ISBN10,
            book.ISBN13,
            book.Categories,
            ThumbnailUrl.Normalize(book.SmallThumbnail),
            ThumbnailUrl.Normalize(book.Thumbnail),
            book.Language,
            book.MaturityRating
        ) { Issn = book.Issn?.Replace("-", "") };
    }

    /// <summary>Extracts the user's library data.</summary>
    public static HasInLibrary RelFromDto(this BookLibraryDataDto book)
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
