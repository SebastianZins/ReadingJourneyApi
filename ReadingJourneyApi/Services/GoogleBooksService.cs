using System.Text.Json;
using ReadingJourneyApi.Models.Google;
using ReadingJourneyApi.Repositories.Google;

public sealed class GoogleBooksService(GoogleBooksApi googleBooksApi)
{
    public async Task<BookSearchResultDto> SearchBooksAsync(
        BookSearchQuery query,
        CancellationToken ct
    )
    {
        if (
            string.IsNullOrWhiteSpace(query.Search)
            && string.IsNullOrWhiteSpace(query.Title)
            && string.IsNullOrWhiteSpace(query.Author)
            && string.IsNullOrWhiteSpace(query.Publisher)
            && string.IsNullOrWhiteSpace(query.Subject)
            && string.IsNullOrWhiteSpace(query.Isbn)
            && string.IsNullOrWhiteSpace(query.Issn)
        )
        {
            throw new ArgumentException("Query cannot be empty");
        }

        string resultString = await googleBooksApi.SearchBooksAsync(
            query.Language,
            query.Search,
            query.Title,
            query.Author,
            query.Publisher,
            query.Subject,
            query.Isbn,
            query.Issn,
            query.NegateTitle,
            query.NegateAuthor,
            query.NegatePublisher,
            query.NegateSubject,
            ct
        );

        GoogleResult resultObject = JsonSerializer.Deserialize<GoogleResult>(resultString)
            ?? new GoogleResult(0, new List<GoogleResultItem>());

        // filter all results without a title
        int numResultsWithOutTitle = resultObject.items.Count(book =>
            !string.IsNullOrWhiteSpace(book.volumeInfo.title)
            || !string.IsNullOrWhiteSpace(book.volumeInfo.description)
            || book.volumeInfo.authors == null
            || book.volumeInfo.authors.Count == 0
        );
        resultObject.totalItems = Math.Max(resultObject.totalItems - numResultsWithOutTitle, 0);
        resultObject.items = resultObject
            .items.Where(book =>
                !string.IsNullOrWhiteSpace(book.volumeInfo.title)
                || !string.IsNullOrWhiteSpace(book.volumeInfo.description)
                || book.volumeInfo.authors == null
                || book.volumeInfo.authors.Count == 0
            )
            .ToList();

        BookSearchResultDto genericResult = resultObject.ToDto();
        return genericResult;
    }
}
