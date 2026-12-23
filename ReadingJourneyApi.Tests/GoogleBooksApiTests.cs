using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using ReadingJourneyApi.Repositories.Google;
using Xunit;
using ReadingJourneyApi.Configuration;
using ReadingJourneyApi.Services;

namespace ReadingJourneyApi.Tests;

public sealed class GoogleBooksApiTests
{
    [Theory]
    [InlineData(0, "de", "0")]
    [InlineData(1, null, "40")]
    public async Task SendsLanguageSeparatelyAndConvertsPageToOffset(
        int page, string? language, string expectedStartIndex)
    {
        using var handler = new CaptureRequestHandler();
        using var client = new HttpClient(handler);
        var api = new GoogleBooksApi(client, Options.Create(new GoogleBooksApiOptions
        {
            Url = "https://books.example/volumes",
            Key = "test-key"
        }));

        await api.SearchBooksAsync(
            page: page,
            language: language,
            search: "Harry Potter",
            title: null,
            author: null,
            publisher: null,
            subject: null,
            isbn: null,
            issn: null);

        var query = QueryHelpers.ParseQuery(handler.RequestUri!.Query);
        Assert.Equal("'Harry Potter'", query["q"].ToString());
        Assert.Equal("40", query["maxResults"].ToString());
        Assert.Equal(expectedStartIndex, query["startIndex"].ToString());
        Assert.Equal(language, query.TryGetValue("langRestrict", out var value) ? value.ToString() : null);
    }

    [Fact]
    public async Task GetsOneVolumeByIdAndMapsItToTheBookDto()
    {
        using var handler = new CaptureRequestHandler("""
            { "kind": "books#volume", "id": "volume-id", "etag": "tag", "volumeInfo": { "title": "Dune" } }
            """);
        using var client = new HttpClient(handler);
        var api = new GoogleBooksApi(client, Options.Create(new GoogleBooksApiOptions
        {
            Url = "https://books.example/volumes",
            Key = "test-key"
        }));
        var service = new GoogleBooksService(api);

        var book = await service.GetBookDetailsByIdAsync("volume-id", CancellationToken.None);

        Assert.Equal("https://books.example/volumes/volume-id", handler.RequestUri?.AbsoluteUri);
        Assert.NotNull(book);
        Assert.Equal("G::volume-id", book.Id);
        Assert.Equal("Dune", book.Title);
    }

    private sealed class CaptureRequestHandler(string responseBody = "{}") : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage
            {
                Content = new StringContent(responseBody)
            });
        }
    }
}
