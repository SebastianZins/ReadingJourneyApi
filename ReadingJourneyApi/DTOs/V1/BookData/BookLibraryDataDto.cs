using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Interfaces.Models;

namespace ReadingJourneyApi.DTOs.V1.BookData
{
    public record BookLibraryDataDto(
        long Created,
        long Updated,
        // Book Data
        string Id,
        int TotalPages,
        string Title,
        string? Subtitle,
        List<string> Authors,
        string? Publisher,
        string? PublishedDate,
        string? Description,
        [property: System.Text.Json.Serialization.JsonPropertyName("isbn10")] string? ISBN10,
        [property: System.Text.Json.Serialization.JsonPropertyName("isbn13")] string? ISBN13,
        List<string> Categories,
        string? SmallThumbnail,
        string? Thumbnail,
        string? Language,
        string? MaturityRating,
        // User Data
        int? ReadPages,
        long? Started,
        long? Finished,
        long? TotalReadingTime,
        string? Comment,
        int? Rating,
        EReadingStatus? Status,
        bool? IsHidden,
        string? Issn = null
    ) : IBookDetails, IBookUserData, IBookLibraryRecord;
}
