using ReadingJourneyApi.DTOs.V1.BookSearch;
using ReadingJourneyApi.Models.BookSearch;

namespace ReadingJourneyApi.Mappings;

public static class BookSearchQueryMapping
{
    public static BookSearchQuery FromDto(this BookSearchQueryDto query)
    {
        return new(
            Page: query.Page,
            Language: query.Language,
            Search: query.Search,
            Title: query.Title,
            Author: query.Author,
            Publisher: query.Publisher,
            Subject: query.Subject,
            Isbn: query.Isbn,
            Issn: query.Issn
        )
        {
            OrderBy = query.OrderBy,
            OrderAscending = query.OrderAscending,
        };
    }
}
