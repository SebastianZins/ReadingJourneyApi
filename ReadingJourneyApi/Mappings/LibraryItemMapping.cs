using ReadingJourneyApi.DTOs.V1.Library;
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
        return new LibraryItem(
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
}
