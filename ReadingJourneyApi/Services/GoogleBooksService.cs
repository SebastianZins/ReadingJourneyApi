using System.Security.Claims;
using System.Text.Json;
using ReadingJourneyApi.DTOs.V1.BookData;
using ReadingJourneyApi.Mappings;
using ReadingJourneyApi.Models.BookSearch;
using ReadingJourneyApi.Models.Google;
using ReadingJourneyApi.Models.Memgraph.Relationships;
using ReadingJourneyApi.Repositories.Google;

namespace ReadingJourneyApi.Services;

public sealed class GoogleBooksService(GoogleBooksApi googleBooksApi, LibraryService libraryService)
{
    public async Task<List<BookDataDto>> SearchBooksAsync(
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
            ct
        );

        GoogleResult? result = JsonSerializer.Deserialize<GoogleResult>(resultString);
        List<GoogleResultItem> books = result?.items?.Where(IsValidSearchResult).ToList() ?? [];
        if (books.Count == 0)
        {
            return [];
        }

        Dictionary<string, HasInLibrary> userData = await libraryService.GetUserDataForBookIds(
            claims,
            books.Select(book => $"G::{book.id}").ToList(),
            ct
        );

        List<BookDataDto> results = books
            .Select(book => book.ToDto(userData.GetValueOrDefault($"G::{book.id}")))
            .ToList();
        return BookOrdering.Sort(results, query.OrderBy, query.OrderAscending);
    }

    private static bool IsValidSearchResult(GoogleResultItem? book)
    {
        return book?.volumeInfo is { pageCount: > 0, authors: { } authors } info
            && !string.IsNullOrWhiteSpace(info.title)
            && authors.Any(author => !string.IsNullOrWhiteSpace(author));
    }

    public async Task<BookDataDto?> GetBookDetailsByIdAsync(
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
        BookDataDto dto = parsedResult.ToDto(userData);
        return dto;
    }
}
