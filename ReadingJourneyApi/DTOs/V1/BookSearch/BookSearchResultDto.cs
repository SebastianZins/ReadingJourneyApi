namespace ReadingJourneyApi.DTOs.V1.BookSearch;

public sealed record BookSearchResultDto(int TotalCount, List<BookSearchItemDto> Items);
