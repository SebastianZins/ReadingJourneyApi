using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using MongoDB.Driver;
using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Interfaces.Database;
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
    [InlineData("books", false)]
    [InlineData("books", true)]
    [InlineData("books/bookId", true)]
    public async Task ListRoutesBindFiltersAndReturnMappedBooks(string route, bool filterByBookId)
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.NodeRow("item", new()
        {
            ["id"] = ItemId.ToString(),
            ["bookId"] = BookId,
            ["title"] = "Dune",
            ["authors"] = new[] { "Frank Herbert" },
            ["readPages"] = 42L,
            ["status"] = "PAUSED",
        }));
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using HttpResponseMessage response = await client.PostAsJsonAsync(Root + route, new
        {
            ids = filterByBookId ? new[] { BookId } : null,
            orderAscending = false,
            orderBy = "title",
            skip = 4,
            limit = 3,
            search = " Dune ",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        LibraryItemDto book = Assert.Single((await response.Content.ReadFromJsonAsync<List<LibraryItemDto>>())!);
        Assert.Equal(ItemId, book.Id);
        Assert.Equal(BookId, book.BookId);
        Assert.Equal("Dune", book.Title);
        Assert.NotNull(book.Authors);
        Assert.Equal("Frank Herbert", Assert.Single(book.Authors));
        Assert.Equal(42, book.ReadPages);
        Assert.Equal(EReadingStatus.PAUSED, book.Status);

        GraphCommand query = Assert.Single(graph.Commands);
        Assert.Equal(OwnerId.ToString(), query.Parameters["p0"]);
        Assert.Contains("u.id = $p0", query.Text);
        Assert.EndsWith("ORDER BY item.title DESC, item.id ASC SKIP 4 LIMIT 3", query.Text);
        if (!filterByBookId)
        {
            Assert.DoesNotContain("item.id IN", query.Text);
            Assert.DoesNotContain("item.bookId IN", query.Text);
            Assert.Equal("Dune", query.Parameters["p1"]);
        }
        else
        {
            Assert.Contains("item.bookId IN $p1", query.Text);
            Assert.Equal(
                BookId,
                Assert.Single(Assert.IsType<object[]>(query.Parameters["p1"]))
            );
            Assert.Equal("Dune", query.Parameters["p2"]);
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

        using HttpResponseMessage response = await client.PostAsJsonAsync(Root + route, new { ids = Array.Empty<string>() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.Content.ReadFromJsonAsync<List<LibraryItemDto>>())!);
        Assert.Empty(Assert.IsType<object[]>(Assert.Single(graph.Commands).Parameters["p1"]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetsAnOwnedBookByProviderIdOrReturnsNoContent(bool exists)
    {
        var graph = exists ? new GraphTestExecutor(GraphTestExecutor.NodeRow("item", new()
        {
            ["id"] = ItemId.ToString(),
            ["bookId"] = BookId,
            ["title"] = "Dune",
        })) : new GraphTestExecutor();
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(TestScheme);
        using HttpResponseMessage response = await client.GetAsync(Root + $"book?id={BookId}");

        Assert.Equal(exists ? HttpStatusCode.OK : HttpStatusCode.NoContent, response.StatusCode);
        if (exists)
        {
            var book = await response.Content.ReadFromJsonAsync<LibraryItemDto>();
            Assert.NotNull(book);
            Assert.Equal(ItemId, book.Id);
            Assert.Equal(BookId, book.BookId);
        }
        GraphCommand query = Assert.Single(graph.Commands);
        Assert.Contains("item.bookId = $p1", query.Text);
        Assert.Equal(OwnerId.ToString(), query.Parameters["p0"]);
        Assert.Equal(BookId, query.Parameters["p1"]);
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
        EReadingStatus? requestedStatus, EReadingStatus expectedStatus
    )
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.Row("createdAt", 123L));
        await using WebApplication app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(TestScheme);
        var book = new { bookId = BookId, title = "Dune", totalPages = 300, status = requestedStatus };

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
        Assert.Equal(OwnerId.ToString(), command.Parameters["sourceId"]);
        Assert.NotEqual(Guid.Empty, Guid.Parse(Assert.IsType<string>(command.Parameters["id"])));
        var properties = Assert.IsType<Dictionary<string, object>>(command.Parameters["props"]);
        Assert.Equal(BookId, properties["bookId"]);
        Assert.Equal(0, properties["readPages"]);
        Assert.Equal(false, properties["isHidden"]);
        Assert.Equal(expectedStatus.ToString(), properties["status"]);
        Assert.Empty(Assert.IsType<List<string>>(properties["authors"]));
        Assert.Equal(expectedStatus == EReadingStatus.READING, properties.ContainsKey("started"));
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

        using var request = new HttpRequestMessage(HttpMethod.Patch, $"{Root}{route}?id={BookId}{queryString}");
        using HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        GraphCommand command = Assert.Single(graph.Commands);
        Assert.True(command.Write);
        Assert.Contains($"WHERE (u.id = $p0) AND item.bookId = $p1 SET item.{property} = $p2", command.Text);
        Assert.Equal(OwnerId.ToString(), command.Parameters["p0"]);
        Assert.Equal(BookId, command.Parameters["p1"]);
        Assert.Equal(expectedValue, command.Parameters["p2"]);
    }
}
