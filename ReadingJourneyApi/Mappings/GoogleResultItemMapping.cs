using ReadingJourneyApi.DTOs.V1.BookSearch;
using ReadingJourneyApi.Models.Google;
using ReadingJourneyApi.Models.Memgraph.Relationships;

namespace ReadingJourneyApi.Mappings;

public static class GoogleResultItemMapping
{
    public static BookSearchItemDto ToDto(this GoogleResultItem item, HasInLibrary? userData)
    {
        return new(
            // Book Data
            "G::" + item.id,
            item.kind,
            item.id,
            item.etag,
            item.volumeInfo.title,
            item.volumeInfo.subtitle,
            item.volumeInfo.authors,
            item.volumeInfo.publisher,
            item.volumeInfo.publishedDate,
            item.volumeInfo.description,
            item.volumeInfo.industryIdentifiers?.Find(i => i.type == "ISBN10")?.identifier,
            item.volumeInfo.industryIdentifiers?.Find(i => i.type == "ISBN13")?.identifier,
            item.volumeInfo.pageCount,
            item.volumeInfo.printType,
            item.volumeInfo.categories,
            item.volumeInfo.maturityRating,
            item.volumeInfo.imageLinks?.smallThumbnail,
            item.volumeInfo.imageLinks?.thumbnail,
            item.volumeInfo.language,
            // User Data
            userData?.ReadPages,
            userData?.Started,
            userData?.Finished,
            userData?.TotalReadingTime,
            userData?.Comment,
            userData?.Rating,
            userData?.Status,
            userData?.IsHidden
        );
    }
}
