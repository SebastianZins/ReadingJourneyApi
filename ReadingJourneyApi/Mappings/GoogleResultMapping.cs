using ReadingJourneyApi.Models.Google;
using ReadingJourneyApi.DTOs.V1.BookSearch;

namespace ReadingJourneyApi.Mappings;

public static class GoogleResultMapping
{
    public static BookSearchResultDto ToDto(this GoogleResult result)
    {
        return new BookSearchResultDto(
            result.totalItems,
            result.items.Select(GoogleResultItemMapping.ToDto).ToList()
        );
    }
}
