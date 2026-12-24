using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Interfaces.Database;
using Xunit;
using static ReadingJourneyApi.Tests.ApiTestHost;

namespace ReadingJourneyApi.Tests;

public sealed class LibraryApiTests
{
    private const string Root = "/api/v1/library/";
    private const string BookId = "provider-edition";
    private static readonly Guid ItemId = Guid.NewGuid();

    [Theory]
    [InlineData("books", null)]
    [InlineData("books/id", "id")]
    [InlineData("books/bookId", "bookId")]
    public async Task ListRoutesBindFiltersAndReturnMappedBooks(string route, string? idField)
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
        await using WebApplication app = await StartApi(graph);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using HttpResponseMessage response = await client.PostAsJsonAsync(Root + route, new
        {
            ids = new[] { ItemId },
            bookIds = new[] { BookId },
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
        Assert.Equal("Frank Herbert", Assert.Single(book.Authors));
        Assert.Equal(42, book.ReadPages);
        Assert.Equal(EReadingStatus.PAUSED, book.Status);

        GraphCommand query = Assert.Single(graph.Commands);
        Assert.Equal(OwnerId.ToString(), query.Parameters["p0"]);
        Assert.Contains("u.id = $p0", query.Text);
        Assert.EndsWith("ORDER BY item.title DESC, item.id ASC SKIP 4 LIMIT 3", query.Text);
        if (idField is null)
        {
            Assert.DoesNotContain("item.id IN", query.Text);
            Assert.DoesNotContain("item.bookId IN", query.Text);
            Assert.Equal("Dune", query.Parameters["p1"]);
        }
        else
        {
            Assert.Contains($"item.{idField} IN $p1", query.Text);
            Assert.Equal(
                idField == "id" ? ItemId.ToString() : BookId,
                Assert.Single(Assert.IsType<object[]>(query.Parameters["p1"]))
            );
            Assert.Equal("Dune", query.Parameters["p2"]);
        }
    }

    [Theory]
    [InlineData("books/id")]
    [InlineData("books/bookId")]
    public async Task FilteredListWithoutIdsReturnsAnEmptyList(string route)
    {
        var graph = new GraphTestExecutor();
        await using WebApplication app = await StartApi(graph);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using HttpResponseMessage response = await client.PostAsJsonAsync(Root + route, new { });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.Content.ReadFromJsonAsync<List<LibraryItemDto>>())!);
        Assert.Empty(Assert.IsType<object[]>(Assert.Single(graph.Commands).Parameters["p1"]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingBookReturnsNoContent(bool internalId)
    {
        var graph = new GraphTestExecutor();
        await using WebApplication app = await StartApi(graph);
        using HttpClient client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(TestScheme);
        string route = internalId ? $"book/id?id={ItemId}" : $"book/bookId?bookId={BookId}";

        using HttpResponseMessage response = await client.GetAsync(Root + route);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        GraphCommand query = Assert.Single(graph.Commands);
        Assert.Equal(OwnerId.ToString(), query.Parameters["p0"]);
        Assert.Equal(internalId ? ItemId.ToString() : BookId, query.Parameters["p1"]);
    }

    [Fact]
    public async Task AnonymousRequestsCannotReadTheLibrary()
    {
        var graph = new GraphTestExecutor();
        await using WebApplication app = await StartApi(graph);
        using HttpClient client = app.GetTestClient();

        using HttpResponseMessage response = await client.GetAsync(Root + $"book/id?id={ItemId}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(graph.Commands);
    }

    [Fact]
    public async Task AddingABookRequiresPostAndXsrfAndWritesForTheAuthenticatedOwner()
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.Row("createdAt", 123L));
        await using WebApplication app = await StartApi(graph);
        using HttpClient client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(TestScheme);
        var book = new LibraryItemDto(
            Id: ItemId, CreatedAt: 0, UpdatedAt: 0, BookId: BookId, IsHidden: false,
            TotalPages: 300, ReadPages: 42, Started: null, Finished: null, TotalReadingTime: null,
            Comment: "", Rating: null, Title: "Dune", Subtitle: null, Authors: ["Frank Herbert"],
            Publisher: null, PublishedDate: null, Categories: ["Science fiction"],
            Status: EReadingStatus.READING
        );

        using HttpResponseMessage get = await client.GetAsync(Root + "book");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, get.StatusCode);
        using HttpResponseMessage withoutXsrf = await client.PostAsJsonAsync(Root + "book", book);
        Assert.Equal(HttpStatusCode.BadRequest, withoutXsrf.StatusCode);
        Assert.Empty(graph.Commands);

        await AuthenticateWithXsrf(client);
        using HttpResponseMessage response = await client.PostAsJsonAsync(Root + "book", book);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        GraphCommand command = Assert.Single(graph.Commands);
        Assert.True(command.Write);
        Assert.Equal(OwnerId.ToString(), command.Parameters["sourceId"]);
        Assert.Equal(ItemId.ToString(), command.Parameters["id"]);
        var properties = Assert.IsType<Dictionary<string, object>>(command.Parameters["props"]);
        Assert.Equal(BookId, properties["bookId"]);
        Assert.Equal(42, properties["readPages"]);
        Assert.Equal("READING", properties["status"]);
        Assert.Equal("Frank Herbert", Assert.Single(Assert.IsType<List<string>>(properties["authors"])));
    }

    [Theory]
    [InlineData("DELETE", "hide", "", "isHidden", true)]
    [InlineData("PATCH", "show", "", "isHidden", false)]
    [InlineData("PATCH", "comment", "&comment=Great%20book", "comment", "Great book")]
    [InlineData("PATCH", "rating", "&rating=4", "rating", 4)]
    public async Task UpdateRoutesWriteTheRequestedValueForTheOwner(
        string method,
        string route,
        string queryString,
        string property,
        object expectedValue
    )
    {
        var graph = new GraphTestExecutor();
        await using WebApplication app = await StartApi(graph);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using var request = new HttpRequestMessage(new HttpMethod(method), $"{Root}{route}?id={ItemId}{queryString}");
        using HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        GraphCommand command = Assert.Single(graph.Commands);
        Assert.True(command.Write);
        Assert.Contains($"WHERE (u.id = $p0) AND item.id = $p1 SET item.{property} = $p2", command.Text);
        Assert.Equal(OwnerId.ToString(), command.Parameters["p0"]);
        Assert.Equal(ItemId.ToString(), command.Parameters["p1"]);
        Assert.Equal(expectedValue, command.Parameters["p2"]);
    }
}
