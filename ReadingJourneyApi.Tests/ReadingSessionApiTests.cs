using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Mappings;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Services;
using System.Security.Claims;
using Xunit;
using static ReadingJourneyApi.Tests.ApiTestHost;

namespace ReadingJourneyApi.Tests;

public sealed class ReadingSessionApiTests(MongoTestFixture mongo)
    : IClassFixture<MongoTestFixture>
{
    private const string Root = "/api/v1/readingSession";
    private const string BookId = "provider-edition";
    private const string OtherBookId = "other-provider-edition";
    private static readonly Guid OtherUserId = Guid.NewGuid();
    private readonly IMongoDatabase database = mongo.CreateDatabase();

    [Theory]
    [InlineData(false, false, 1, 200)]
    [InlineData(true, false, 0, 300)]
    [InlineData(false, true, 0, 200)]
    public async Task ListFiltersByOwnerBookAndStateAndAppliesPaging(
        bool onlyRunning, bool onlyPaused, int skip, long expectedStart
    )
    {
        await Collection.InsertManyAsync([
            Session(OwnerId, BookId, 300),
            Session(OwnerId, BookId, 200, paused: true),
            Session(OwnerId, BookId, 100, end: 150, paused: true),
            Session(OwnerId, OtherBookId, 500, paused: true),
            Session(OtherUserId, BookId, 600, paused: true),
        ]);
        await using var app = await StartApi(new GraphTestExecutor(), database);
        using var client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using var response = await client.PostAsJsonAsync(Root, new GetReadingSessionQueryDto(
            BookId, Skip: skip, Limit: 1, OnlyRunning: onlyRunning, OnlyPaused: onlyPaused
        ));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        ReadingSessionDto session = Assert.Single((await response.Content.ReadFromJsonAsync<List<ReadingSessionDto>>())!);
        Assert.Equal(OwnerId, session.UserId);
        Assert.Equal(BookId, session.BookId);
        Assert.Equal(expectedStart, session.SessionStart);
    }

    [Fact]
    public async Task OneBookCanHaveMultipleIndependentSessionsPerReader()
    {
        var first = Session(OwnerId, BookId, 100, end: 150);
        var second = Session(OwnerId, BookId, 200);
        var foreign = Session(OtherUserId, BookId, 300);
        var otherBook = Session(OwnerId, OtherBookId, 400);
        await Collection.InsertManyAsync([first, second, foreign, otherBook]);
        await using var app = await StartApi(new GraphTestExecutor(), database);
        using var client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using var response = await client.PostAsJsonAsync(Root, new GetReadingSessionQueryDto(BookId));
        response.EnsureSuccessStatusCode();
        var sessions = await response.Content.ReadFromJsonAsync<List<ReadingSessionDto>>();
        Assert.NotNull(sessions);
        Assert.Equal([second.Id, first.Id], sessions.Select(s => s.Id));
        Assert.All(sessions, session =>
        {
            Assert.Equal(OwnerId, session.UserId);
            Assert.Equal(BookId, session.BookId);
        });

        using var deleted = await client.DeleteAsync(SessionUrl(first.Id));
        deleted.EnsureSuccessStatusCode();
        Assert.Equal(second.ToDto(), await client.GetFromJsonAsync<ReadingSessionDto>(SessionUrl(second.Id)));
        Assert.Equal(3, await Collection.CountDocumentsAsync(FilterDefinition<ReadingSession>.Empty));
    }

    [Fact]
    public async Task GetAndDeleteAreScopedToTheAuthenticatedOwner()
    {
        ReadingSession owned = Session(OwnerId, BookId, 100);
        ReadingSession foreign = Session(OtherUserId, BookId, 200);
        await Collection.InsertManyAsync([owned, foreign]);
        await using var app = await StartApi(new GraphTestExecutor(), database);
        using var client = app.GetTestClient();

        using var anonymous = await client.GetAsync(SessionUrl(owned.Id));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        await AuthenticateWithXsrf(client);
        Assert.Equal(owned.ToDto(), await client.GetFromJsonAsync<ReadingSessionDto>(SessionUrl(owned.Id)));
        using var hidden = await client.GetAsync(SessionUrl(foreign.Id));
        Assert.Equal(HttpStatusCode.NoContent, hidden.StatusCode);
        using var foreignDelete = await client.DeleteAsync(SessionUrl(foreign.Id));
        using var ownDelete = await client.DeleteAsync(SessionUrl(owned.Id));
        Assert.Equal(HttpStatusCode.OK, foreignDelete.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ownDelete.StatusCode);
        Assert.Equal(foreign.Id, (await Collection.Find(x => true).SingleAsync()).Id);
    }

    [Fact]
    public async Task PatchChecksOwnerAndVersionAndPreservesBookAndCreationTime()
    {
        ReadingSession owned = Session(OwnerId, BookId, 100);
        ReadingSession foreign = Session(OtherUserId, BookId, 200);
        await Collection.InsertManyAsync([owned, foreign]);
        await using var app = await StartApi(new GraphTestExecutor(), database);
        using var client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using var forbidden = await client.PatchAsJsonAsync(Root, foreign.ToDto() with { UserId = OwnerId, IsPaused = true });
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);
        Assert.False((await Collection.Find(x => x.Id == foreign.Id).SingleAsync()).IsPaused);

        var update = owned.ToDto() with
        {
            CreatedAt = 0, UserId = OtherUserId, BookId = OtherBookId,
            SessionEnd = 250, SessionEndPage = 33,
        };
        using var success = await client.PatchAsJsonAsync(Root, update);
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        using var stale = await client.PatchAsJsonAsync(Root, update with { SessionEndPage = 99 });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var saved = await client.GetFromJsonAsync<ReadingSessionDto>(SessionUrl(owned.Id));
        Assert.NotNull(saved);
        Assert.Equal(OwnerId, saved.UserId);
        Assert.Equal(BookId, saved.BookId);
        Assert.Equal(owned.CreatedAt, saved.CreatedAt);
        Assert.True(saved.UpdatedAt > owned.UpdatedAt);
        Assert.Equal(250, saved.SessionEnd);
        Assert.Equal(33, saved.SessionEndPage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LibraryRemovalOnlyDeletesSessionsForTheOwnedEntry(bool found)
    {
        ReadingSession target = Session(OwnerId, BookId, 100);
        ReadingSession otherBook = Session(OwnerId, OtherBookId, 200);
        ReadingSession otherUser = Session(OtherUserId, BookId, 300);
        ReadingSession earlier = Session(OwnerId, BookId, 50, end: 90);
        await Collection.InsertManyAsync([earlier, target, otherBook, otherUser]);
        var graph = found ? new GraphTestExecutor(GraphTestExecutor.LibraryRow(new()
        {
            ["id"] = Guid.NewGuid().ToString(),
            ["bookId"] = BookId,
        })) : new GraphTestExecutor();
        await using var app = await StartApi(graph, database);
        using var client = app.GetTestClient();
        await AuthenticateWithXsrf(client);
        using var response = await client.DeleteAsync($"/api/v1/library/remove?id={BookId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(found ? 2 : 1, graph.Commands.Count);
        Assert.Equal(found, graph.Commands.Any(command => command.Write));
        Assert.All(graph.Commands, command => Assert.Equal(BookId, command.Parameters["bookId"]));
        var remaining = await Collection.Find(x => true).SortBy(x => x.SessionStart).ToListAsync();
        Guid[] expected = found ? [otherBook.Id, otherUser.Id] : [earlier.Id, target.Id, otherBook.Id, otherUser.Id];
        Assert.Equal(expected, remaining.Select(session => session.Id));
    }

    [Fact]
    public async Task ClearingTheLibraryAlsoClearsOnlyTheOwnersSessions()
    {
        ReadingSession foreign = Session(OtherUserId, BookId, 300);
        await Collection.InsertManyAsync([Session(OwnerId, BookId, 100), Session(OwnerId, OtherBookId, 200), foreign]);
        var graph = new GraphTestExecutor();
        await using var app = await StartApi(graph, database);
        using var scope = app.Services.CreateScope();
        var owner = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", OwnerId.ToString())], TestScheme));

        await scope.ServiceProvider.GetRequiredService<LibraryService>().RemoveAllFromUserLibraryAsync(owner, default);

        Assert.True(Assert.Single(graph.Commands).Write);
        Assert.Equal(foreign.Id, (await Collection.Find(x => true).SingleAsync()).Id);
    }

    private IMongoCollection<ReadingSession> Collection => new MongoContext(database).Collection<ReadingSession>("readingSessions");

    private static string SessionUrl(Guid id) => $"{Root}?sessionId={id}";

    private static ReadingSession Session(Guid owner, string book, long start, long? end = null, bool paused = false)
    {
        return new ReadingSession { UserId = owner, BookId = book, SessionStart = start, SessionEnd = end, IsPaused = paused };
    }

}
