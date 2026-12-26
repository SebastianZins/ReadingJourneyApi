using ReadingJourneyApi.DTOs.V1.BookSearch;
using ReadingJourneyApi.Models.Google;
using ReadingJourneyApi.Models.Memgraph.Relationships;

namespace ReadingJourneyApi.Mappings;

public static class GoogleResultMapping
{
    public static BookSearchResultDto ToDto(
        this GoogleResult result,
        Dictionary<string, HasInLibrary> userData
    )
    {
        return new BookSearchResultDto(
            result.totalItems,
            result
                .items.Select(
                    (book) =>
                        book.ToDto(
                            userData.ContainsKey($"G::{book.id}") ? userData[$"G::{book.id}"] : null
                        )
                )
                .ToList()
        );
    }
}
