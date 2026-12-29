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
    [InlineData(false, 1, 200)]
    [InlineData(true, 0, 300)]
    public async Task ListFiltersByOwnerBookAndStateAndAppliesPaging(
        bool onlyRunning, int skip, long expectedStart
    )
    {
        await Collection.InsertManyAsync([
            Session(OwnerId, BookId, 300),
            Session(OwnerId, BookId, 200),
            Session(OwnerId, BookId, 100, end: 150),
            Session(OwnerId, OtherBookId, 500),
            Session(OtherUserId, BookId, 600),
        ]);
        await using var app = await StartApi(new GraphTestExecutor(), database);
        using var client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        using var response = await client.PostAsJsonAsync(Root, new GetReadingSessionQueryDto(
            BookId, Skip: skip, Limit: 1, OnlyRunning: onlyRunning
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

        using var forbidden = await client.PatchAsJsonAsync(Root, foreign.ToDto() with { UserId = OwnerId });
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);

        var update = owned.ToDto() with
        {
            CreatedAt = 0, UserId = OtherUserId, BookId = OtherBookId,
            SessionEnd = 250, SessionEndPage = 33, ExcludeFromStatistics = true,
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
        Assert.True(saved.ExcludeFromStatistics);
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

    [Fact]
    public async Task ReadingWorkflowEnforcesOneTimerAndReplaysCorrections()
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.LibraryRow(
            new() { ["bookId"] = BookId, ["totalPages"] = 100 },
            new() { ["readPages"] = 10 }
        ));
        await using var app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);
        await new MongoInitializer(new MongoContext(database), database).Initialize(default);

        async Task Act(ReadingAction command, HttpStatusCode expected = HttpStatusCode.OK)
        {
            using var response = await client.PostAsJsonAsync(Root + "/action", command);
            Assert.Equal(expected, response.StatusCode);
        }

        await Act(new("start", BookId));
        await Act(new("start", BookId), HttpStatusCode.Conflict);
        ReadingSession active = await Collection.Find(x => x.UserId == OwnerId).SingleAsync();
        Assert.Equal(10, active.SessionStartPage);
        await Act(new("stop", BookId, active.Id, active.UpdatedAt, 95), HttpStatusCode.BadRequest);
        await Act(new("stop", BookId, active.Id, active.UpdatedAt, 20));
        Assert.Equal(30, graph.Commands.Last().Parameters["pages"]);
        await Act(new("stop", BookId, active.Id, active.UpdatedAt, 10), HttpStatusCode.Conflict);
        await Act(new("manual", BookId, Pages: -3, Start: 100, End: 200));
        await Act(new("manual", BookId, Pages: 1, Start: 150, End: 300), HttpStatusCode.BadRequest);
        ReadingSession corrected = await Collection.Find(x => x.Id == active.Id).SingleAsync();
        Assert.Equal(7, corrected.SessionStartPage);
        Assert.Equal(27, corrected.SessionEndPage);
        ReadingSession early = await Collection.Find(x => x.SessionStart == 100).SingleAsync();
        await Act(new("edit", BookId, early.Id, early.UpdatedAt, 5, 120, 400));
        Assert.Equal(35, graph.Commands.Last().Parameters["pages"]);
        early = await Collection.Find(x => x.SessionStart == 120).SingleAsync();
        await Act(new("delete", BookId, early.Id, early.UpdatedAt));
        Assert.Equal(30, graph.Commands.Last().Parameters["pages"]);
        await Act(new("status", BookId, Status: Enums.EReadingStatus.FINISHED));
        await Act(new("start", BookId));
        ReadingSession reread = await Collection.Find(x => x.SessionEnd == null).SingleAsync();
        Assert.Equal(0, reread.SessionStartPage);
        await Act(new("stop", BookId, reread.Id, reread.UpdatedAt, Status: Enums.EReadingStatus.FINISHED));
        Assert.Equal("FINISHED", graph.Commands.Last().Parameters["status"]);
        Assert.Equal(100, graph.Commands.Last().Parameters["pages"]);
        ReadingSession closed = await Collection.Find(x => x.Id == reread.Id).SingleAsync();
        Assert.Equal(closed.SessionEnd, graph.Commands.Last().Parameters["finished"]);
        Assert.Equal(100, closed.PagesRead);
        using var summary = await client.GetAsync(Root + "/summary?bookId=" + BookId);
        summary.EnsureSuccessStatusCode();
        var result = await summary.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal(2, result.GetProperty("count").GetInt32());
        var history = result.GetProperty("cycles");
        Assert.Equal(2, history.GetArrayLength());
        Assert.Equal(20, history[1].GetProperty("positivePages").GetInt32());
        Assert.Equal(100, history[0].GetProperty("readPages").GetInt32());
        Assert.Equal(
            history[1].GetProperty("totalReadingTime").GetInt64() + history[0].GetProperty("totalReadingTime").GetInt64(),
            history[0].GetProperty("allTimeDuration").GetInt64()
        );
        using var removal = await client.DeleteAsync("/api/v1/library/remove?id=" + BookId);
        removal.EnsureSuccessStatusCode();
        Assert.Empty(await Collection.Find(x => x.UserId == OwnerId).ToListAsync());
        Assert.Empty(await database.GetCollection<ReadingCycle>("readingCycles").Find(x => x.UserId == OwnerId).ToListAsync());
    }

    [Fact]
    public async Task SwitchRequiresStoppingFirstAndCancelPreservesProgress()
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.LibraryRow(
            new() { ["bookId"] = BookId },
            new() { ["readPages"] = 42 }
        ));
        await using var app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);
        ReadingSession foreign = Session(OtherUserId, BookId, 120);
        await Collection.InsertOneAsync(foreign);

        async Task<HttpStatusCode> Send(ReadingAction command)
        {
            using var response = await client.PostAsJsonAsync(Root + "/action", command);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.NotFound, await Send(new("delete", BookId, foreign.Id, foreign.UpdatedAt)));
        Assert.Equal(HttpStatusCode.OK, await Send(new("start", BookId)));
        Assert.Equal(HttpStatusCode.Conflict, await Send(new("start", OtherBookId)));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new("status", BookId, Status: Enums.EReadingStatus.PAUSED)));
        ReadingSession row = await Collection.Find(x => x.UserId == OwnerId).SingleAsync();
        Assert.Equal(HttpStatusCode.OK, await Send(new("delete", BookId, row.Id, row.UpdatedAt)));
        Assert.Equal(HttpStatusCode.OK, await Send(new("status", BookId, Status: Enums.EReadingStatus.PAUSED)));
        Assert.Equal("PAUSED", graph.Commands.Last().Parameters["status"]);
        Assert.Equal(42, graph.Commands.Last().Parameters["pages"]);
        Assert.Equal(HttpStatusCode.OK, await Send(new("start", BookId)));
        row = await Collection.Find(x => x.UserId == OwnerId).SingleAsync();
        Assert.Equal(HttpStatusCode.OK, await Send(new("stop", BookId, row.Id, row.UpdatedAt, 0)));
        Assert.Equal(42, graph.Commands.Last().Parameters["pages"]);
        Assert.Equal(HttpStatusCode.OK, await Send(new("start", OtherBookId)));
        Assert.Equal(1, await Collection.CountDocumentsAsync(x => x.UserId == OtherUserId));
    }

    [Theory]
    [InlineData(true, "d,c,b")]
    [InlineData(false, "c,b,a")]
    public async Task HomeRanksThreeVisibleReadingBooksAndSelectsCurrentOrLastSession(
        bool active,
        string expected
    )
    {
        var graph = new GraphTestExecutor(
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "a" }, new() { ["status"] = "READING" }),
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "b" }, new() { ["status"] = "READING" }),
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "c" }, new() { ["status"] = "READING" }),
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "d" }, new() { ["status"] = "READING" }),
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "hidden" }, new() { ["status"] = "READING", ["isHidden"] = true }),
            GraphTestExecutor.LibraryRow(new() { ["bookId"] = "unused" }, new() { ["status"] = "READING" })
        );
        await Collection.InsertManyAsync([
            Session(OwnerId, "a", 100, 110),
            Session(OwnerId, "b", 200, 220),
            Session(OwnerId, "b", 230, 240),
            Session(OwnerId, "hidden", 250, 260),
            Session(OwnerId, "c", 300, 330),
            Session(OwnerId, "d", active ? 400 : 10, active ? null : 30),
            Session(OtherUserId, "unused", 500)
        ]);
        await using var app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);
        ReadingHomeDto? home = await client.GetFromJsonAsync<ReadingHomeDto>(Root + "/home");
        Assert.NotNull(home);
        Assert.Equal(expected.Split(','), home.Books.Select(x => x.Id));
        Assert.Equal(home.Books.First().Id, home.SessionBook!.Id);
        Assert.Equal(home.SessionBook.Id, home.Session!.BookId);
        Assert.Equal(active, home.Session.SessionEnd == null);
        Assert.Equal("READING", Assert.Single(graph.Commands).Parameters["status"]);
    }

    [Fact]
    public async Task HomeWithoutOwnActivityIsEmpty()
    {
        await Collection.InsertOneAsync(Session(OtherUserId, BookId, 100));
        var graph = new GraphTestExecutor();
        await using var app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);
        ReadingHomeDto? home = await client.GetFromJsonAsync<ReadingHomeDto>(Root + "/home");
        Assert.NotNull(home);
        Assert.Null(home.Session);
        Assert.Empty(home.Books);
        Assert.Empty(graph.Commands);
    }

    [Fact]
    public async Task ManualPositionDoesNotCountAsActivityAndSurvivesRecalculation()
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.LibraryRow(
            new() { ["bookId"] = BookId, ["totalPages"] = 350 }
        ));
        await using var app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        async Task Act(ReadingAction command, HttpStatusCode expected = HttpStatusCode.OK)
        {
            using var response = await client.PostAsJsonAsync(Root + "/action", command);
            Assert.Equal(expected, response.StatusCode);
        }

        await Act(new("position", BookId, Pages: -1), HttpStatusCode.BadRequest);
        await Act(new("position", BookId, Pages: 351), HttpStatusCode.BadRequest);
        await Act(new("position", BookId, Pages: 200));
        Assert.Equal(200, graph.Commands.Last().Parameters["pages"]);
        Assert.Empty(await Collection.Find(x => true).ToListAsync());
        await Act(new("start", BookId));
        await Act(new("position", BookId, Pages: 120), HttpStatusCode.Conflict);
        ReadingSession row = await Collection.Find(x => true).SingleAsync();
        Assert.Equal(200, row.SessionStartPage);
        await Act(new("stop", BookId, row.Id, row.UpdatedAt, 12));
        ReadingCycle cycle = await database.GetCollection<ReadingCycle>("readingCycles").Find(x => true).SingleAsync();
        Assert.Equal(12, cycle.PositivePages);
        Assert.Equal(212, cycle.ReadPages);
        await Act(new("position", BookId, Pages: 250));
        row = await Collection.Find(x => true).SingleAsync();
        await Act(new("delete", BookId, row.Id, row.UpdatedAt));
        Assert.Equal(250, graph.Commands.Last().Parameters["pages"]);
    }

    [Theory]
    [InlineData(0, 200, 50, 250)]
    [InlineData(200, 250, 50, 300)]
    [InlineData(200, 100, 50, 150)]
    [InlineData(0, 131, 46, 177)]
    public async Task ManualPageIsTheBoundaryForFollowingSessions(int previous, int position, int delta, int expected)
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.LibraryRow(
            new() { ["bookId"] = BookId, ["totalPages"] = 500 }
        ));
        await using var app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        async Task Act(ReadingAction command)
        {
            using var response = await client.PostAsJsonAsync(Root + "/action", command);
            response.EnsureSuccessStatusCode();
        }

        async Task<ReadingSession> Track(int start, int pages)
        {
            await Act(new("start", BookId));
            ReadingSession active = await Collection.Find(x => x.SessionEnd == null).SingleAsync();
            Assert.Equal(start, active.SessionStartPage);
            await Act(new("stop", BookId, active.Id, active.UpdatedAt, pages));
            Assert.Equal(start + pages, graph.Commands.Last().Parameters["pages"]);
            ReadingSession closed = await Collection.Find(x => x.Id == active.Id).SingleAsync();
            Assert.Equal(start, closed.SessionStartPage);
            Assert.Equal(start + pages, closed.SessionEndPage);
            return closed;
        }

        if (previous > 0)
            await Act(new("manual", BookId, Pages: previous, Start: 100, End: 200));
        await Act(new("position", BookId, Pages: position));
        ReadingSession row = await Track(position, delta);
        Assert.Equal(expected, row.SessionEndPage);
        if (position == 131)
            await Track(177, 30);

        // A corrected start time may predate the entry of the page number.
        await Act(new("edit", BookId, row.Id, row.UpdatedAt, delta, 300, 400));
        List<ReadingSession> rows = await Collection.Find(x => true).SortBy(x => x.SessionStart).ToListAsync();
        if (previous > 0)
            Assert.Equal(previous, rows[0].SessionEndPage);
        ReadingSession edited = rows.Single(x => x.Id == row.Id);
        Assert.Equal(position, edited.SessionStartPage);
        Assert.Equal(expected, edited.SessionEndPage);
        ReadingCycle cycle = await database.GetCollection<ReadingCycle>("readingCycles").Find(x => true).SingleAsync();
        Assert.Equal(position == 131 ? 207 : expected, cycle.ReadPages);
        Assert.Equal(cycle.ReadPages, graph.Commands.Last().Parameters["pages"]);
        Assert.Equal(previous + delta + (position == 131 ? 30 : 0), cycle.PositivePages);
        if (position == 131)
        {
            Assert.Equal(177, rows.Last().SessionStartPage);
            Assert.Equal(207, rows.Last().SessionEndPage);
        }
    }

    [Fact]
    public async Task BackfilledSessionsRespectEachManualBoundaryWithoutChangingPreviousSessions()
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.LibraryRow(
            new() { ["bookId"] = BookId, ["totalPages"] = 500 }
        ));
        await using var app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);
        async Task Act(ReadingAction command)
        {
            using var response = await client.PostAsJsonAsync(Root + "/action", command);
            response.EnsureSuccessStatusCode();
        }

        await Act(new("position", BookId, Pages: 131));
        await Act(new("manual", BookId, Pages: 46, Start: 100, End: 200));
        Assert.Equal(177, graph.Commands.Last().Parameters["pages"]);
        await Act(new("manual", BookId, Pages: 30, Start: 300, End: 400));
        Assert.Equal(207, graph.Commands.Last().Parameters["pages"]);
        await Act(new("position", BookId, Pages: 100));
        await Act(new("manual", BookId, Pages: 50, Start: 500, End: 600));
        Assert.Equal(150, graph.Commands.Last().Parameters["pages"]);
        List<ReadingSession> rows = await Collection.Find(x => true).SortBy(x => x.SessionStart).ToListAsync();
        Assert.Equal([131, 177, 100], rows.Select(x => x.SessionStartPage).ToArray());
        Assert.Equal([177, 207, 150], rows.Select(x => x.SessionEndPage!.Value).ToArray());
    }

    [Fact]
    public async Task ExcludingSessionsPreservesProgressAndHistoryAndCanBeReversed()
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.LibraryRow(
            new() { ["bookId"] = BookId, ["totalPages"] = 500 }
        ));
        await using var app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        await AuthenticateWithXsrf(client);

        async Task Act(ReadingAction command)
        {
            using var response = await client.PostAsJsonAsync(Root + "/action", command);
            response.EnsureSuccessStatusCode();
        }

        async Task Check(int progress, int pages, int count, long duration)
        {
            ReadingCycle cycle = await database.GetCollection<ReadingCycle>("readingCycles").Find(x => true).SingleAsync();
            Assert.Equal(progress, cycle.ReadPages);
            Assert.Equal(pages, cycle.PositivePages);
            Assert.Equal(count, cycle.SessionCount);
            Assert.Equal(duration, cycle.TotalReadingTime);
            Assert.Equal(progress, graph.Commands.Last().Parameters["pages"]);
            Assert.Equal(duration, graph.Commands.Last().Parameters["duration"]);
        }

        await Act(new("manual", BookId, Pages: 20, Start: 100, End: 400));
        await Check(20, 20, 1, 300);
        ReadingSession first = await Collection.Find(x => true).SingleAsync();
        Assert.False(first.ExcludeFromStatistics);
        await Act(new("manual", BookId, Pages: 10, Start: 500, End: 800, ExcludeFromStatistics: true));
        await Check(30, 20, 1, 300);
        ReadingSession second = await Collection.Find(x => x.SessionStart == 500).SingleAsync();
        var dto = await client.GetFromJsonAsync<ReadingSessionDto>(SessionUrl(second.Id));
        Assert.True(dto!.ExcludeFromStatistics);
        using var include = await client.PatchAsJsonAsync(Root, dto with { ExcludeFromStatistics = false });
        include.EnsureSuccessStatusCode();
        await Check(30, 30, 2, 600);

        await Act(new("edit", BookId, first.Id, first.UpdatedAt, 20, 100, 400, ExcludeFromStatistics: true));
        await Check(30, 10, 1, 300);
        first = await Collection.Find(x => x.Id == first.Id).SingleAsync();
        await Act(new("edit", BookId, first.Id, first.UpdatedAt, 25, 100, 450));
        await Check(35, 10, 1, 300);
        await Act(new("start", BookId));
        ReadingSession active = await Collection.Find(x => x.SessionEnd == null).SingleAsync();
        Assert.Equal(35, active.SessionStartPage);
        await Act(new("stop", BookId, active.Id, active.UpdatedAt, 7, ExcludeFromStatistics: true));
        await Check(42, 10, 1, 300);
        Assert.Equal(3, await Collection.CountDocumentsAsync(x => true));
        ReadingSession stopped = await Collection.Find(x => x.Id == active.Id).SingleAsync();
        Assert.True(stopped.ExcludeFromStatistics);
        Assert.Equal(42, stopped.SessionEndPage);
        await Act(new("delete", BookId, stopped.Id, stopped.UpdatedAt));
        await Check(35, 10, 1, 300);
    }

    [Fact]
    public async Task GoalsAreScopedToTheSignedInAccountAndPeriod()
    {
        await using var app = await StartApi(new GraphTestExecutor(), database);
        using HttpClient client = app.GetTestClient();
        const string write = Root + "/statistics/goals?year=2024";
        const string read = Root + "/statistics?zone=UTC&year=2024";
        await AuthenticateWithXsrf(client);
        var year = new ReadingGoals(30, 5000, 15, 200);
        var month = new ReadingGoals(3, 300, 10, 29);
        (await client.PutAsJsonAsync(write, year)).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(write + "&month=2", month)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(write + "&month=2", new { days = 30 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(write, new { minutes = -1 })).StatusCode);
        Assert.Equal(month, (await client.GetFromJsonAsync<StatisticsResult>(read + "&month=2"))!.Goals);
        (await client.PutAsJsonAsync(write + "&month=2", new ReadingGoals())).EnsureSuccessStatusCode();
        Assert.Null((await client.GetFromJsonAsync<StatisticsResult>(read + "&month=2"))!.Goals);
        Assert.Equal(year, (await client.GetFromJsonAsync<StatisticsResult>(read))!.Goals);
        var settings = await new MongoContext(database).UserSettings.Find(x => x.UserId == OwnerId).SingleAsync();
        Assert.Single(settings.ReadingGoals);
    }

    [Fact]
    public async Task StatisticsRespectOwnerInitialBalanceCorrectionsAndExclusions()
    {
        var graph = new GraphTestExecutor(GraphTestExecutor.LibraryRow(
            new() { ["bookId"] = BookId, ["totalPages"] = 500 }
        ));
        await using var app = await StartApi(graph, database);
        using HttpClient client = app.GetTestClient();
        const string url = Root + "/statistics?zone=UTC";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
        await AuthenticateWithXsrf(client);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url + "&month=3")).StatusCode);
        await Collection.InsertOneAsync(Session(OtherUserId, BookId, 0, 100000));
        foreach (ReadingAction action in new ReadingAction[]
        {
            new("initial", BookId, Pages: 200),
            new("manual", BookId, Pages: 50, Start: 0, End: 3600000),
            new("position", BookId, Pages: 350),
            new("manual", BookId, Pages: 150, Start: 3600001, End: 7200000, ExcludeFromStatistics: true)
        })
            (await client.PostAsJsonAsync(Root + "/action", action)).EnsureSuccessStatusCode();

        var result = await client.GetFromJsonAsync<StatisticsResult>(url);
        Assert.Equal(new StatisticsPoint(250, 3600000, 0.5, 50), result!.Current.Total);
        Assert.Equal(200, result.Current.Untracked);
        var detail = await client.GetFromJsonAsync<DayEntry[]>(Root + "/statistics/day?zone=UTC&date=1970-01-01");
        Assert.Equal(50, Assert.Single(detail!).Pages);
        var month = await client.GetFromJsonAsync<StatisticsResult>(url + "&year=1970&month=1");
        Assert.Equal(new StatisticsPoint(50, 3600000, 0.1, 50), month!.Current.Total);

        ReadingSession midnight = Session(OwnerId, BookId, 84600000, 88200000);
        midnight.PagesRead = 20;
        await Collection.InsertOneAsync(midnight);
        var split = await client.GetFromJsonAsync<DayEntry[]>(Root + "/statistics/day?zone=UTC&date=1970-01-02");
        DayEntry entry = Assert.Single(split!);
        Assert.Equal(10, entry.Pages);
        Assert.Equal(86400000, entry.Start);
        Assert.True(entry.Continued);
        Assert.False(entry.Continues);
        var updated = await client.GetFromJsonAsync<StatisticsResult>(url + "&year=1970&month=1");
        Assert.Equal(new StatisticsPoint(70, 7200000, 0.14, 35), updated!.Current.Total);
    }

    private IMongoCollection<ReadingSession> Collection => new MongoContext(database).Collection<ReadingSession>("readingSessions");

    private static string SessionUrl(Guid id) => $"{Root}?sessionId={id}";

    private static ReadingSession Session(Guid owner, string book, long start, long? end = null)
    {
        return new ReadingSession { UserId = owner, BookId = book, SessionStart = start, SessionEnd = end };
    }

}
