using System.Net;
using Microsoft.AspNetCore.WebUtilities;
using ReadingJourneyApi.Configuration;

namespace ReadingJourneyApi.Repositories.Google;

public sealed class GoogleBooksApi(HttpClient httpClient, IOptions<GoogleBooksApiOptions> options)
{
    public async Task<string> SearchBooksAsync(
        int page,
        string? language,
        string? search,
        string? title,
        string? author,
        string? publisher,
        string? subject,
        string? isbn,
        string? issn,
        bool negateTitle = false,
        bool negateAuthor = false,
        bool negatePublisher = false,
        bool negateSubject = false,
        CancellationToken ct = default
    )
    {
        string query = CreateQuery(
            search,
            title,
            author,
            publisher,
            subject,
            isbn,
            issn,
            negateTitle,
            negateAuthor,
            negatePublisher,
            negateSubject
        );

        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        GoogleBooksApiOptions settings = options.Value;
        string url = QueryHelpers.AddQueryString(settings.Url, "q", query);
        if (!string.IsNullOrWhiteSpace(language))
        {
            url = QueryHelpers.AddQueryString(url, "langRestrict", language.Trim());
        }
        url = QueryHelpers.AddQueryString(url, "maxResults", "40");
        url = QueryHelpers.AddQueryString(url, "startIndex", (40 * page).ToString());

        using HttpRequestMessage request = new(HttpMethod.Get, url);
        Console.WriteLine("URL: " + url);
        request.Headers.Add("x-goog-api-key", settings.Key);

        Console.WriteLine($"Query google books: [{url}]");

        using HttpResponseMessage response = await httpClient.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    public async Task<string?> GetVolumeAsync(string volumeId, CancellationToken ct)
    {
        GoogleBooksApiOptions settings = options.Value;
        var uri = new UriBuilder(settings.Url);
        uri.Path = $"{uri.Path.TrimEnd('/')}/{Uri.EscapeDataString(volumeId)}";

        using HttpRequestMessage request = new(HttpMethod.Get, uri.Uri);
        request.Headers.Add("x-goog-api-key", settings.Key);
        using HttpResponseMessage response = await httpClient.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    private string CreateQuery(
        string? search,
        string? title,
        string? author,
        string? publisher,
        string? subject,
        string? isbn,
        string? issn,
        bool negateTitle = false,
        bool negateAuthor = false,
        bool negatePublisher = false,
        bool negateSubject = false
    )
    {
        List<string> queries = [];

        if (!string.IsNullOrWhiteSpace(search))
        {
            queries.Add($"'{search}'");
        }

        if (!string.IsNullOrWhiteSpace(title))
        {
            string negatePrefix = negateTitle ? "-" : "";
            queries.Add($"{negatePrefix}intitle:'{title}'");
        }

        if (!string.IsNullOrWhiteSpace(author))
        {
            string negatePrefix = negateAuthor ? "-" : "";
            queries.Add($"{negatePrefix}inauthor:'{author}'");
        }

        if (!string.IsNullOrWhiteSpace(publisher))
        {
            string negatePrefix = negatePublisher ? "-" : "";
            queries.Add($"{negatePrefix}inpublisher:'{publisher}'");
        }

        if (!string.IsNullOrWhiteSpace(subject))
        {
            string negatePrefix = negateSubject ? "-" : "";
            queries.Add($"{negatePrefix}subject:'{subject}'");
        }

        if (!string.IsNullOrWhiteSpace(isbn))
        {
            queries.Add($"isbn:'{isbn}'");
        }

        if (!string.IsNullOrWhiteSpace(issn))
        {
            queries.Add($"issn:'{issn}'");
        }

        return string.Join(" ", queries);
    }
}
