using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using ReadingJourneyApi.Repositories.Google;
using Xunit;

public sealed class GoogleBooksApiTests
{
    [Theory]
    [InlineData("de")]
    [InlineData(null)]
    public async Task LanguageIsSentOutsideTheSearchText(string? language)
    {
        using var handler = new CaptureRequestHandler();
        using var client = new HttpClient(handler);
        var api = new GoogleBooksApi(client, Options.Create(new GoogleBooksApiOptions
        {
            Url = "https://books.example/volumes",
            Key = "test-key"
        }));

        await api.SearchBooksAsync(language, "Harry Potter", null, null, null, null, null, null);

        var query = QueryHelpers.ParseQuery(handler.RequestUri!.Query);
        Assert.Equal("Harry Potter", query["q"].ToString());
        Assert.Equal(language, query.TryGetValue("langRestrict", out var value) ? value.ToString() : null);
    }

    private sealed class CaptureRequestHandler : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage
            {
                Content = new StringContent("{}")
            });
        }
    }
}
