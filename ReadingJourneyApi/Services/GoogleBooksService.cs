using System.Security.Claims;
using System.Text.Json;
using Neo4j.Driver;
using ReadingJourneyApi.DTOs.V1.BookSearch;
using ReadingJourneyApi.Mappings;
using ReadingJourneyApi.Models.BookSearch;
using ReadingJourneyApi.Models.Google;
using ReadingJourneyApi.Models.Memgraph.Relationships;
using ReadingJourneyApi.Repositories.Google;

namespace ReadingJourneyApi.Services;

public sealed class GoogleBooksService(GoogleBooksApi googleBooksApi, LibraryService libraryService)
{
    public async Task<BookSearchResultDto> SearchBooksAsync(
        ClaimsPrincipal claims,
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
            query.Page,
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
        if (resultObject.items == null)
        {
            resultObject.items = new List<GoogleResultItem>();
        }

        // filter all results without a title
        int numResultsWithEmpty = resultObject.items.Count(book =>
            string.IsNullOrWhiteSpace(book.volumeInfo.title)
            || string.IsNullOrWhiteSpace(book.volumeInfo.description)
            || book.volumeInfo.authors == null
            || book.volumeInfo.authors.Count == 0
        );
        resultObject.totalItems = Math.Max(resultObject.totalItems - numResultsWithEmpty, 0);
        resultObject.items = resultObject
            .items.Where(book =>
                !string.IsNullOrWhiteSpace(book.volumeInfo.title)
                && !string.IsNullOrWhiteSpace(book.volumeInfo.description)
                && book.volumeInfo.authors != null
                && book.volumeInfo.authors.Count > 0
            )
            .ToList();

        Dictionary<string, HasInLibrary> userData = await libraryService.GetUserDataForBookIds(
            claims,
            resultObject.items.Select(book => "G::" + book.id).ToList(),
            ct
        );

        BookSearchResultDto genericResult = resultObject.ToDto(userData);
        return genericResult;
    }

    public async Task<BookSearchItemDto?> GetBookDetailsByIdAsync(
        string id,
        CancellationToken ct,
        ClaimsPrincipal claims
    )
    {
        string? result = await googleBooksApi.GetVolumeAsync(id, ct);

        if (result is null)
        {
            return null;
        }

        GoogleResultItem? parsedResult = JsonSerializer.Deserialize<GoogleResultItem>(result);
        HasInLibrary? userData = await libraryService.GetUserDataForBookId(
            claims,
            $"G::{parsedResult!.id}",
            ct
        );
        BookSearchItemDto dto = parsedResult.ToDto(userData);
        return dto;
    }
}
