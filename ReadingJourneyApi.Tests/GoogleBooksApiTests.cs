using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ReadingJourneyApi.Configuration;
using ReadingJourneyApi.DTOs.V1.BookData;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Mappings;
using ReadingJourneyApi.Models.Google;
using ReadingJourneyApi.Repositories.Google;
using Xunit;
using static ReadingJourneyApi.Tests.ApiTestHost;

namespace ReadingJourneyApi.Tests;

public sealed class GoogleBooksApiTests(MongoTestFixture mongo) : IClassFixture<MongoTestFixture>
{
    [Theory]
    [InlineData("978-0-441-17271-9")]
    [InlineData("979-10-91146-13-5")]
    [InlineData("9780441172719")]
    public async Task SendsScannedBooksAsPlainSearchTerms(string search)
    {
        using var handler = new CaptureRequestHandler();
        using var client = new HttpClient(handler);
        var api = new GoogleBooksApi(client, TestOptions());

        await api.SearchBooksAsync(0, null, search, null, null, null, null, null, null);

        var query = QueryHelpers.ParseQuery(handler.RequestUri!.Query);
        Assert.Equal(search, query["q"].ToString());
        Assert.False(query.ContainsKey("langRestrict"));
    }

    [Theory]
    [InlineData(0, "de", "0")]
    [InlineData(1, null, "40")]
    public async Task SendsLanguageSeparatelyAndConvertsPageToOffset(
        int page,
        string? language,
        string expectedStartIndex
    )
    {
        using var handler = new CaptureRequestHandler();
        using var client = new HttpClient(handler);
        var api = new GoogleBooksApi(client, TestOptions());

        await api.SearchBooksAsync(
            page: page,
            language: language,
            search: "Harry Potter",
            title: null,
            author: null,
            publisher: null,
            subject: null,
            isbn: null,
            issn: null
        );

        var query = QueryHelpers.ParseQuery(handler.RequestUri!.Query);
        Assert.Equal("'Harry Potter'", query["q"].ToString());
        Assert.Equal("40", query["maxResults"].ToString());
        Assert.Equal(expectedStartIndex, query["startIndex"].ToString());
        Assert.Equal(
            language,
            query.TryGetValue("langRestrict", out var value) ? value.ToString() : null
        );
    }

    [Theory]
    [InlineData("publishedDate", true, "G::b,G::a,G::c")]
    [InlineData("publishedDate", false, "G::a,G::b,G::c")]
    [InlineData("isbn", true, "G::b,G::a,G::c")]
    [InlineData("status", false, "G::b,G::a,G::c")]
    public async Task SortsSearchPageAfterJoiningReaderData(
        string orderBy,
        bool orderAscending,
        string expected
    )
    {
        using var handler = new CaptureRequestHandler(
            """
            { "items": [
                { "id": "c", "volumeInfo": { "title":"C", "authors":["C"], "pageCount":1 } },
                { "id": "a", "volumeInfo": { "title":"A", "authors":["A"], "pageCount":1,
                    "publishedDate":"2024", "industryIdentifiers":[{"type":"ISBN_13","identifier":"999"}] } },
                { "id": "b", "volumeInfo": { "title":"B", "authors":["B"], "pageCount":1,
                    "publishedDate":"2010-03", "industryIdentifiers":[{"type":"ISBN_10","identifier":"111"}] } }
            ] }
            """
        );
        var graph = new GraphTestExecutor(
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "G::b" }, ReadingData())
        );
        await using WebApplication app = await StartSearchApi(graph, handler);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);
        using var response = await client.PostAsJsonAsync(
            "/api/v1/search/search",
            new { search = "test", orderBy, orderAscending }
        );
        response.EnsureSuccessStatusCode();
        string json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"isbn13\":\"999\"", json);
        Assert.Contains("\"isbn10\":\"111\"", json);
        var books = await response.Content.ReadFromJsonAsync<List<BookDataDto>>();
        Assert.Equal(expected.Split(','), books!.Select(book => book.Id));
    }

    [Fact]
    public async Task AdvancedSearchBindsEachGoogleFilterAndEncodesSpecialCharacters()
    {
        using var handler = new CaptureRequestHandler("""{"totalItems":0}""");
        var graph = new GraphTestExecutor();
        await using WebApplication app = await StartSearchApi(graph, handler);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using var response = await client.PostAsJsonAsync("/api/v1/search/search", new
        {
            page = 2,
            language = " en ",
            title = "Dune",
            author = "Frank Herbert",
            publisher = "A & B",
            subject = "Science Fiction",
            isbn = "9780441172719",
            issn = "1234-5678",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var query = QueryHelpers.ParseQuery(handler.RequestUri!.Query);
        Assert.Equal(
            "intitle:'Dune' inauthor:'Frank Herbert' inpublisher:'A & B' "
                + "subject:'Science Fiction' isbn:'9780441172719' issn:'1234-5678'",
            query["q"].ToString()
        );
        Assert.Equal("en", query["langRestrict"].ToString());
        Assert.Equal("80", query["startIndex"].ToString());
        Assert.Empty(graph.Commands);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DetailsMapTheVolumeAndOnlyTheCurrentReadersData(bool inLibrary)
    {
        using var handler = new CaptureRequestHandler(
            """
            { "kind": "books#volume", "id": "volume-id", "etag": "tag", "volumeInfo": { "title": "Dune", "imageLinks": { "smallThumbnail": "http://books.google.com/small" } } }
            """
        );
        var graph = inLibrary
            ? new GraphTestExecutor(GraphTestExecutor.Row("userData", ReadingData()))
            : new GraphTestExecutor();
        await using WebApplication app = await StartSearchApi(graph, handler);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        var book = await client.GetFromJsonAsync<BookDataDto>(DetailsUrl);

        Assert.Equal("https://books.example/volumes/volume-id", handler.RequestUri?.AbsoluteUri);
        Assert.NotNull(book);
        Assert.Equal("G::volume-id", book.Id);
        Assert.Equal("Dune", book.Title);
        Assert.Equal("https://books.google.com/small", book.SmallThumbnail);
        Assert.Null(book.Thumbnail);
        AssertReadingData(book, inLibrary);

        var command = Assert.Single(graph.Commands);
        Assert.False(command.Write);
        Assert.Contains("u.id = $userId AND item.bookId = $id", command.Text);
        Assert.Equal(OwnerId.ToString(), command.Parameters["userId"]);
        Assert.Equal(book.Id, command.Parameters["id"]);
    }

    [Fact]
    public async Task SearchLoadsOnlyCompleteResultsInOneBatchAndMatchesReadingDataByBookId()
    {
        using var handler = new CaptureRequestHandler(
            """
            { "totalItems": 13, "items": [
                { "kind": "books#volume", "id": "other", "etag": "a",
                  "volumeInfo": { "title": "Dune Messiah", "pageCount": 1, "authors": [null, " ", "Frank Herbert"] } },
                { "kind": "books#volume", "id": "incomplete", "etag": "b",
                  "volumeInfo": { "title": "Dune", "authors": ["Frank Herbert"] } },
                { "kind": "books#volume", "id": "volume-id", "etag": "c",
                  "volumeInfo": { "title": "Dune", "description": "Novel", "authors": ["Frank Herbert"],
                    "pageCount": 412, "categories": ["Fiction"], "language": "en",
                    "imageLinks": {
                      "smallThumbnail": " HTTP://BOOKS.GOOGLE.COM/books/content?id=x%2By&zoom=5 ",
                      "thumbnail": "https://books.google.com/books/content?id=x%2By&zoom=1"
                    } } }
            ] }
            """
        );
        var graph = new GraphTestExecutor(
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "G::volume-id" }, ReadingData())
        );
        await using WebApplication app = await StartSearchApi(graph, handler);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using var response = await client.PostAsJsonAsync(
            "/api/v1/search/search",
            new { search = "Dune" }
        );
        response.EnsureSuccessStatusCode();
        var books = await response.Content.ReadFromJsonAsync<List<BookDataDto>>();

        Assert.NotNull(books);
        string[] ids = ["G::other", "G::volume-id"];
        Assert.Equal(ids, books.Select(book => book.Id));
        Assert.Equal(1, books[0].TotalPages);
        Assert.Null(books[0].Description);
        Assert.Equal("Frank Herbert", Assert.Single(books[0].Authors));
        Assert.Empty(books[0].Categories);
        Assert.Null(books[0].SmallThumbnail);
        Assert.Null(books[0].Thumbnail);
        AssertReadingData(books[0], false);
        Assert.Equal("Dune", books[1].Title);
        Assert.Equal(412, books[1].TotalPages);
        Assert.Equal("Fiction", Assert.Single(books[1].Categories));
        Assert.Equal("en", books[1].Language);
        Assert.Equal("https://books.google.com/books/content?id=x%2By&zoom=5", books[1].SmallThumbnail);
        Assert.Equal("https://books.google.com/books/content?id=x%2By&zoom=1", books[1].Thumbnail);
        AssertReadingData(books[1], true);

        var command = Assert.Single(graph.Commands);
        Assert.False(command.Write);
        Assert.Contains("u.id = $userId AND item.bookId IN $ids", command.Text);
        Assert.Equal(OwnerId.ToString(), command.Parameters["userId"]);
        Assert.Equal(ids, Assert.IsType<string[]>(command.Parameters["ids"]));
    }

    [Theory]
    [InlineData("""{ "totalItems": 0 }""")]
    [InlineData("""
        { "totalItems": 10, "items": [
            { "id": "missing-info" },
            { "id": "null-info", "volumeInfo": null },
            { "id": "no-title", "volumeInfo": { "pageCount": 2, "authors": ["A"] } },
            { "id": "blank-title", "volumeInfo": { "title": "  ", "pageCount": 2, "authors": ["A"] } },
            { "id": "no-pages", "volumeInfo": { "title": "T", "authors": ["A"], "description": "D" } },
            { "id": "zero", "volumeInfo": { "title": "T", "pageCount": 0, "authors": ["A"] } },
            { "id": "negative", "volumeInfo": { "title": "T", "pageCount": -1, "authors": ["A"] } },
            { "id": "no-authors", "volumeInfo": { "title": "T", "pageCount": 2 } },
            { "id": "empty", "volumeInfo": { "title": "T", "pageCount": 2, "authors": [] } },
            { "id": "blank", "volumeInfo": { "title": "T", "pageCount": 2, "authors": [null, "", "  "] } }
        ] }
        """)]
    public async Task SearchWithNoValidBooksReturnsEmptyArrayWithoutLibraryLookup(string json)
    {
        using var handler = new CaptureRequestHandler(json);
        var graph = new GraphTestExecutor();
        await using WebApplication app = await StartSearchApi(graph, handler);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using var response = await client.PostAsJsonAsync("/api/v1/search/search", new { search = "Dune" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.Content.ReadFromJsonAsync<List<BookDataDto>>())!);
        Assert.Empty(graph.Commands);
    }

    [Fact]
    public async Task MissingVolumeReturnsNoContentWithoutReadingTheLibrary()
    {
        using var handler = new CaptureRequestHandler(status: HttpStatusCode.NotFound);
        var graph = new GraphTestExecutor();
        await using WebApplication app = await StartSearchApi(graph, handler);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using var response = await client.GetAsync(DetailsUrl);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.NotNull(handler.RequestUri);
        Assert.Empty(graph.Commands);
    }

    [Fact]
    public void PrefersLargerCoverAndKeepsSmallListThumbnail()
    {
        GoogleResultItem item = new()
        {
            id = "book",
            volumeInfo = new()
            {
                imageLinks = new()
                {
                    medium = "http://books.google.com/medium",
                    thumbnail = "https://books.google.com/thumbnail",
                    smallThumbnail = "https://books.google.com/small"
                }
            }
        };
        BookDataDto result = item.ToDto(null);
        Assert.Equal("https://books.google.com/medium", result.Thumbnail);
        Assert.Equal("https://books.google.com/small", result.SmallThumbnail);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData("/relative/cover", null)]
    [InlineData("https://", null)]
    [InlineData("data:image/png;base64,abc", null)]
    [InlineData("http://books.google.com.example/cover", "http://books.google.com.example/cover")]
    [InlineData(" http://books.google.com/cover?id=xy&zoom=1 ", "https://books.google.com/cover?id=xy&zoom=1")]
    public void MapsThumbnailIndependentlyOfSmallThumbnail(string? source, string? expected)
    {
        var item = new GoogleResultItem
        {
            id = "volume-id",
            volumeInfo = new() { imageLinks = new() { thumbnail = source } }
        };

        BookDataDto book = item.ToDto(null);

        Assert.Equal(expected, book.Thumbnail);
        Assert.Null(book.SmallThumbnail);
    }

    private const string DetailsUrl = "/api/v1/search/details?id=G::volume-id";

    private static IOptions<GoogleBooksApiOptions> TestOptions() =>
        Options.Create(
            new GoogleBooksApiOptions { Url = "https://books.example/volumes", Key = "test-key" }
        );

    private Task<WebApplication> StartSearchApi(GraphTestExecutor graph, HttpMessageHandler handler)
    {
        return StartApi(graph, mongo.CreateDatabase(), services =>
        {
            services.AddSingleton(TestOptions());
            services
                .AddHttpClient<GoogleBooksApi>()
                .ConfigurePrimaryHttpMessageHandler(() => handler);
        });
    }

    private static Dictionary<string, object> ReadingData() =>
        new()
        {
            ["readPages"] = 42L,
            ["started"] = 100L,
            ["finished"] = 500L,
            ["totalReadingTime"] = 250L,
            ["comment"] = "Personal",
            ["rating"] = 4L,
            ["status"] = "PAUSED",
            ["isHidden"] = true,
        };

    private static void AssertReadingData(BookDataDto book, bool inLibrary)
    {
        Assert.Equal(inLibrary ? 42 : null, book.ReadPages);
        Assert.Equal(inLibrary ? 100L : null, book.Started);
        Assert.Equal(inLibrary ? 500L : null, book.Finished);
        Assert.Equal(inLibrary ? 250L : null, book.TotalReadingTime);
        Assert.Equal(inLibrary ? "Personal" : null, book.Comment);
        Assert.Equal(inLibrary ? 4 : null, book.Rating);
        Assert.Equal(inLibrary ? EReadingStatus.PAUSED : null, book.Status);
        Assert.Equal(inLibrary ? true : null, book.IsHidden);
    }

    private sealed class CaptureRequestHandler(
        string responseBody = "{}",
        HttpStatusCode status = HttpStatusCode.OK
    ) : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            RequestUri = request.RequestUri;
            return Task.FromResult(
                new HttpResponseMessage(status) { Content = new StringContent(responseBody) }
            );
        }
    }
}
