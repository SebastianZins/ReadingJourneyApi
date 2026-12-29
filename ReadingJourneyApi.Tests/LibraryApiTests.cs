using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using MongoDB.Driver;
using ReadingJourneyApi.DTOs.V1.BookData;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Models.MongoDB;
using Xunit;
using static ReadingJourneyApi.Tests.ApiTestHost;

namespace ReadingJourneyApi.Tests;

public sealed class LibraryApiTests(MongoTestFixture mongo) : IClassFixture<MongoTestFixture>
{
    private const string Root = "/api/v1/library/";
    private const string BookId = "provider-edition";
    private static readonly Guid ItemId = Guid.NewGuid();
    private readonly IMongoDatabase database = mongo.CreateDatabase();

    [Theory]
    [InlineData("978-0-441-17271-9")]
    [InlineData("9780441172719")]
    public async Task SearchesStoredIsbnWithOrWithoutSeparators(string search)
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.LibraryRow(
            new() { ["bookId"] = BookId, ["isbN13"] = "9780441172719" },
            new() { ["status"] = "READING" }
        ));
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Root + "books", new { search, status = EReadingStatus.READING }
        );
        response.EnsureSuccessStatusCode();
        Assert.Contains("\"isbn13\":\"9780441172719\"", await response.Content.ReadAsStringAsync());
        GraphCommand query = Assert.Single(graph.Commands);
        Assert.Equal("9780441172719", query.Parameters["searchIsbn"]);
        Assert.Contains("replace(replace(coalesce(item.isbN13, item.isbn13, ''), '-', ''), ' ', '') = $searchIsbn", query.Text);
        Assert.Contains("rel.status = $status", query.Text);
        Assert.Equal("READING", query.Parameters["status"]);
    }

    [Theory]
    [InlineData("createdAt", "rel.createdAt")]
    [InlineData("updatedAt", "rel.updatedAt")]
    [InlineData("unknown", "rel.createdAt")]
    public async Task LibraryUsesPersonalTimestampsAndFallsBackToCreation(
        string orderBy,
        string expected
    )
    {
        var graph = new GraphTestExecutor();
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);
        using var response = await client.PostAsJsonAsync(
            Root + "books",
            new { orderBy, orderAscending = false }
        );
        response.EnsureSuccessStatusCode();
        Assert.EndsWith(
            $"ORDER BY {expected} DESC, item.bookId ASC",
            Assert.Single(graph.Commands).Text
        );
    }

    [Theory]
    [InlineData(true, "a,b,c,d")]
    [InlineData(false, "b,a,c,d")]
    public async Task LastReadUsesLatestOwnSessionAndKeepsMissingDatesLast(
        bool ascending,
        string expected
    )
    {
        var graph = new GraphTestExecutor(
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "d" }),
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "b" }),
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "c" }),
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "a" })
        );
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);
        await database
            .GetCollection<ReadingSession>("readingSessions")
            .InsertManyAsync([
                new()
                {
                    UserId = OwnerId,
                    BookId = "b",
                    SessionStart = 10,
                    SessionEnd = 15,
                },
                new()
                {
                    UserId = OwnerId,
                    BookId = "a",
                    SessionStart = 40,
                },
                new()
                {
                    UserId = OwnerId,
                    BookId = "b",
                    SessionStart = 30,
                    SessionEnd = 50,
                },
                new()
                {
                    UserId = Guid.NewGuid(),
                    BookId = "d",
                    SessionStart = 100,
                },
            ]);

        using var response = await client.PostAsJsonAsync(
            Root + "books",
            new { orderBy = "lastRead", orderAscending = ascending }
        );
        response.EnsureSuccessStatusCode();
        var books = await response.Content.ReadFromJsonAsync<List<BookLibraryDataDto>>();
        Assert.Equal(expected.Split(','), books!.Select(book => book.Id));
        Assert.DoesNotContain("ORDER BY", Assert.Single(graph.Commands).Text);
    }

    [Theory]
    [InlineData("language")]
    [InlineData("title")]
    [InlineData("subtitle")]
    [InlineData("author")]
    [InlineData("publisher")]
    [InlineData("subject")]
    [InlineData("isbn")]
    [InlineData("publishedDate")]
    [InlineData("status")]
    public async Task LibrarySortsMappedFieldsInBothDirections(string orderBy)
    {
        var graph = new GraphTestExecutor(
            GraphTestExecutor.LibraryRow(
                new()
                {
                    ["bookId"] = "a",
                    ["title"] = "Z",
                    ["subtitle"] = "Z",
                    ["authors"] = new[] { "Z" },
                    ["publisher"] = "Z",
                    ["categories"] = new[] { "Z" },
                    ["language"] = "fr",
                    ["isbn13"] = "999",
                    ["publishedDate"] = "2024-01",
                },
                new() { ["status"] = "CANCELED" }
            ),
            GraphTestExecutor.LibraryRow(
                new()
                {
                    ["bookId"] = "b",
                    ["title"] = "A",
                    ["subtitle"] = "A",
                    ["authors"] = new[] { "A" },
                    ["publisher"] = "A",
                    ["categories"] = new[] { "A" },
                    ["language"] = "de",
                    ["isbn10"] = "111",
                    ["publishedDate"] = "1999",
                },
                new() { ["status"] = "UNREAD" }
            )
        );
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);
        foreach (bool orderAscending in new[] { true, false })
        {
            using var response = await client.PostAsJsonAsync(
                Root + "books",
                new { orderBy, orderAscending }
            );
            response.EnsureSuccessStatusCode();
            var books = await response.Content.ReadFromJsonAsync<List<BookLibraryDataDto>>();
            Assert.Equal(orderAscending ? "b" : "a", books![0].Id);
        }
    }

    [Theory]
    [InlineData("books", false)]
    [InlineData("books", true)]
    [InlineData("books/bookId", true)]
    public async Task ListRoutesBindFiltersAndReturnMappedBooks(string route, bool filterByBookId)
    {
        var graph = new GraphTestExecutor(
            GraphTestExecutor.LibraryRow(
                new()
                {
                    ["id"] = ItemId.ToString(),
                    ["bookId"] = BookId,
                    ["title"] = "Dune",
                    ["authors"] = new[] { "Frank Herbert" },
                    ["totalPages"] = 300L,
                    ["categories"] = new[] { "Fiction" },
                    ["smallThumbnail"] = "http://books.google.com/cover?zoom=5&id=abc",
                    ["thumbnail"] = "https://covers.example/large?size=2&v=1",
                    ["createdAt"] = 100L,
                },
                new()
                {
                    ["createdAt"] = 200L,
                    ["updatedAt"] = 300L,
                    ["isHidden"] = true,
                    ["readPages"] = 42L,
                    ["status"] = "PAUSED",
                }
            )
        );
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Root + route,
            new
            {
                ids = filterByBookId ? new[] { BookId } : null,
                orderAscending = false,
                language = " de ",
                title = " Dune ",
                author = " Herbert ",
                subject = " Fiction ",
                publisher = " Ace ",
                isbn = " 1234567890 ",
                issn = " 1234-5678 ",
                status = EReadingStatus.PAUSED,
                search = " Dune ",
            }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        BookLibraryDataDto book = Assert.Single(
            (await response.Content.ReadFromJsonAsync<List<BookLibraryDataDto>>())!
        );
        Assert.Equal(BookId, book.Id);
        Assert.Equal("Dune", book.Title);
        Assert.NotNull(book.Authors);
        Assert.Equal("Frank Herbert", Assert.Single(book.Authors));
        Assert.Equal(300, book.TotalPages);
        Assert.Equal("Fiction", Assert.Single(book.Categories));
        Assert.Equal("https://books.google.com/cover?zoom=5&id=abc", book.SmallThumbnail);
        Assert.Equal("https://covers.example/large?size=2&v=1", book.Thumbnail);
        Assert.True(book.IsHidden);
        Assert.Equal(200L, book.Created);
        Assert.Equal(300L, book.Updated);
        Assert.Equal(42, book.ReadPages);
        Assert.Equal(EReadingStatus.PAUSED, book.Status);

        GraphCommand query = Assert.Single(graph.Commands);
        Assert.Equal(OwnerId.ToString(), query.Parameters["userId"]);
        Assert.Contains("u.id = $userId", query.Text);
        Assert.EndsWith("ORDER BY rel.createdAt DESC, item.bookId ASC", query.Text);
        Assert.Contains("item.language, '')) CONTAINS toLower($language)", query.Text);
        Assert.Contains("item.title, '')) CONTAINS toLower($title)", query.Text);
        Assert.Contains("item.publisher, '')) CONTAINS toLower($publisher)", query.Text);
        Assert.Contains(
            "item.authors, []) WHERE toLower(entry) CONTAINS toLower($author)",
            query.Text
        );
        Assert.Contains(
            "item.categories, []) WHERE toLower(entry) CONTAINS toLower($subject)",
            query.Text
        );
        Assert.Contains("coalesce(item.isbN13, item.isbn13", query.Text);
        Assert.Contains("coalesce(item.isbN10, item.isbn10", query.Text);
        Assert.Contains("item.issn, '')) CONTAINS toLower($issn)", query.Text);
        Assert.Contains("rel.status = $status", query.Text);
        Assert.Equal("de", query.Parameters["language"]);
        Assert.Equal("Dune", query.Parameters["title"]);
        Assert.Equal("Ace", query.Parameters["publisher"]);
        Assert.Equal("Herbert", query.Parameters["author"]);
        Assert.Equal("Fiction", query.Parameters["subject"]);
        Assert.Equal("1234567890", query.Parameters["isbn"]);
        Assert.Equal("1234-5678", query.Parameters["issn"]);
        Assert.Equal("PAUSED", query.Parameters["status"]);
        if (!filterByBookId)
        {
            Assert.DoesNotContain("item.id IN", query.Text);
            Assert.DoesNotContain("item.bookId IN", query.Text);
            Assert.Equal("Dune", query.Parameters["search"]);
        }
        else
        {
            Assert.Contains("item.bookId IN $ids", query.Text);
            Assert.Equal(BookId, Assert.Single(Assert.IsType<string[]>(query.Parameters["ids"])));
            Assert.Equal("Dune", query.Parameters["search"]);
        }
    }

    [Theory]
    [InlineData("books")]
    [InlineData("books/bookId")]
    public async Task ExplicitlyEmptyIdFilterReturnsAnEmptyList(string route)
    {
        var graph = new GraphTestExecutor();
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Root + route,
            new { ids = Array.Empty<string>() }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.Content.ReadFromJsonAsync<List<BookLibraryDataDto>>())!);
        Assert.Empty(Assert.IsType<string[]>(Assert.Single(graph.Commands).Parameters["ids"]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetsAnOwnedBookByProviderIdOrReturnsNoContent(bool exists)
    {
        var graph = exists
            ? new GraphTestExecutor(
                GraphTestExecutor.LibraryRow(
                    new()
                    {
                        ["id"] = ItemId.ToString(),
                        ["bookId"] = BookId,
                        ["title"] = "Dune",
                    },
                    new() { ["comment"] = "Personal", ["rating"] = 5L }
                )
            )
            : new GraphTestExecutor();
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(TestScheme);
        using HttpResponseMessage response = await client.GetAsync(Root + $"book?id={BookId}");

        Assert.Equal(exists ? HttpStatusCode.OK : HttpStatusCode.NoContent, response.StatusCode);
        if (exists)
        {
            var book = await response.Content.ReadFromJsonAsync<BookLibraryDataDto>();
            Assert.NotNull(book);
            Assert.Equal(BookId, book.Id);
            Assert.Equal("Personal", book.Comment);
            Assert.Equal(5, book.Rating);
        }
        GraphCommand query = Assert.Single(graph.Commands);
        Assert.Contains("item.bookId = $bookId", query.Text);
        Assert.Equal(OwnerId.ToString(), query.Parameters["userId"]);
        Assert.Equal(BookId, query.Parameters["bookId"]);
    }

    [Fact]
    public async Task AnonymousRequestsCannotReadTheLibrary()
    {
        var graph = new GraphTestExecutor();
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();

        using HttpResponseMessage response = await client.GetAsync(Root + $"book?id={BookId}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(graph.Commands);
    }

    [Theory]
    [InlineData(null, EReadingStatus.UNREAD)]
    [InlineData(EReadingStatus.READING, EReadingStatus.READING)]
    public async Task AddingABookUsesPutAndXsrfAndFillsServerDefaults(
        EReadingStatus? requestedStatus,
        EReadingStatus expectedStatus
    )
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.Row("createdAt", 123L));
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(TestScheme);
        var book = new
        {
            id = BookId,
            title = "Dune",
            totalPages = 300,
            authors = new[] { "Frank Herbert" },
            categories = Array.Empty<string>(),
            status = requestedStatus,
        };

        using HttpResponseMessage withoutXsrf = await client.PutAsJsonAsync(Root + "book", book);
        Assert.Equal(HttpStatusCode.BadRequest, withoutXsrf.StatusCode);
        Assert.Empty(graph.Commands);

        await AuthenticateWithXsrf(client);
        using HttpResponseMessage unsupported = await client.PostAsJsonAsync(Root + "book", book);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, unsupported.StatusCode);
        using HttpResponseMessage response = await client.PutAsJsonAsync(Root + "book", book);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        GraphCommand command = Assert.Single(graph.Commands);
        Assert.True(command.Write);
        Assert.Equal(OwnerId.ToString(), command.Parameters["userId"]);
        var metadata = Assert.IsType<Dictionary<string, object>>(command.Parameters["book"]);
        Assert.NotEqual(Guid.Empty, Guid.Parse(Assert.IsType<string>(metadata["id"])));
        Assert.Equal(BookId, metadata["bookId"]);
        Assert.DoesNotContain("status", metadata.Keys);
        var properties = Assert.IsType<Dictionary<string, object>>(command.Parameters["data"]);
        Assert.Equal(0, properties["readPages"]);
        Assert.Equal(false, properties["isHidden"]);
        Assert.Equal(expectedStatus.ToString(), properties["status"]);
        Assert.Equal(
            "Frank Herbert",
            Assert.Single(Assert.IsType<List<string>>(metadata["authors"]))
        );
        Assert.Equal(expectedStatus == EReadingStatus.READING, properties.ContainsKey("started"));
    }

    [Fact]
    public async Task PutKeepsExplicitReadingDatesAndWritesPersonalFieldsOnlyOnTheEdge()
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.Row("createdAt", 123L));
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using var response = await client.PutAsJsonAsync(
            Root + "book",
            new
            {
                id = BookId,
                title = "Dune",
                totalPages = 300,
                authors = new[] { "Frank Herbert" },
                categories = new[] { "Fiction" },
                smallThumbnail = "  http://books.google.com/cover?zoom=5&id=abc ",
                thumbnail = "https://covers.example/large?size=2&v=1",
                isHidden = true,
                readPages = 50,
                started = 100L,
                finished = 300L,
                totalReadingTime = 200L,
                comment = "Personal",
                rating = 5,
                status = EReadingStatus.PAUSED,
            }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var command = Assert.Single(graph.Commands);
        var data = Assert.IsType<Dictionary<string, object>>(command.Parameters["data"]);
        var book = Assert.IsType<Dictionary<string, object>>(command.Parameters["book"]);
        Assert.Equal("Fiction", Assert.Single(Assert.IsType<List<string>>(book["categories"])));
        Assert.Equal("https://books.google.com/cover?zoom=5&id=abc", book["smallThumbnail"]);
        Assert.Equal("https://covers.example/large?size=2&v=1", book["thumbnail"]);
        Assert.Equal(100L, data["started"]);
        Assert.Equal(300L, data["finished"]);
        Assert.Equal(200L, data["totalReadingTime"]);
        Assert.Equal(50, data["readPages"]);
        Assert.Equal(true, data["isHidden"]);
        Assert.Equal("Personal", data["comment"]);
        Assert.Equal(5, data["rating"]);
        Assert.Equal("PAUSED", data["status"]);
        Assert.Equal(["updatedAt"], data.Keys.Intersect(book.Keys));
    }

    [Theory]
    [InlineData("hide", "", "isHidden", true)]
    [InlineData("show", "", "isHidden", false)]
    [InlineData("comment", "&comment=Great%20book", "comment", "Great book")]
    [InlineData("rating", "&rating=4", "rating", 4)]
    public async Task UpdateRoutesWriteTheRequestedValueForTheOwner(
        string route,
        string queryString,
        string property,
        object expectedValue
    )
    {
        var graph = new GraphTestExecutor();
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            $"{Root}{route}?id={BookId}{queryString}"
        );
        using HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        GraphCommand command = Assert.Single(graph.Commands);
        Assert.True(command.Write);
        Assert.Contains(
            $"WHERE u.id = $userId AND item.bookId = $bookId SET rel.{property} = $value",
            command.Text
        );
        Assert.Equal(OwnerId.ToString(), command.Parameters["userId"]);
        Assert.Equal(BookId, command.Parameters["bookId"]);
        Assert.Equal(expectedValue, command.Parameters["value"]);
    }
}
