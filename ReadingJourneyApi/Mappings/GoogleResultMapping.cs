using ReadingJourneyApi.Models.Google;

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
