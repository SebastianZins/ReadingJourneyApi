using ReadingJourneyApi.DTOs.V1.BookData;
using ReadingJourneyApi.Models.Google;
using ReadingJourneyApi.Models.Memgraph.Relationships;

namespace ReadingJourneyApi.Mappings;

public static class GoogleResultItemMapping
{
    public static BookDataDto ToDto(this GoogleResultItem item, HasInLibrary? userData)
    {
        return new(
            // Book Data
            "G::" + item.id,
            item.volumeInfo.pageCount ?? 0,
            item.volumeInfo.title ?? string.Empty,
            item.volumeInfo.subtitle,
            item.volumeInfo.authors?.Where(author => !string.IsNullOrWhiteSpace(author)).ToList() ?? [],
            item.volumeInfo.publisher,
            item.volumeInfo.publishedDate,
            item.volumeInfo.description,
            item.volumeInfo.industryIdentifiers?.Find(i => i.type is "ISBN10" or "ISBN_10")?.identifier,
            item.volumeInfo.industryIdentifiers?.Find(i => i.type is "ISBN13" or "ISBN_13")?.identifier,
            item.volumeInfo.categories ?? new List<string>(),
            ThumbnailUrl.Normalize(item.volumeInfo.imageLinks?.smallThumbnail),
            ThumbnailUrl.Normalize(item.volumeInfo.imageLinks?.medium)
                ?? ThumbnailUrl.Normalize(item.volumeInfo.imageLinks?.large)
                ?? ThumbnailUrl.Normalize(item.volumeInfo.imageLinks?.extraLarge)
                ?? ThumbnailUrl.Normalize(item.volumeInfo.imageLinks?.small)
                ?? ThumbnailUrl.Normalize(item.volumeInfo.imageLinks?.thumbnail),
            item.volumeInfo.language,
            item.volumeInfo.maturityRating,
            // User Data
            userData?.ReadPages,
            userData?.Started,
            userData?.Finished,
            userData?.TotalReadingTime,
            userData?.Comment,
            userData?.Rating,
            userData?.Status,
            userData?.IsHidden,
            item.volumeInfo.industryIdentifiers?.Find(i => i.type == "ISSN")?.identifier?.Replace("-", "")
        );
    }
}
