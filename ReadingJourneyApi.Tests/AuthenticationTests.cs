using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Mongo2Go;
using MongoDB.Driver;
using OtpNet;
using Xunit;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using ReadingJourneyApi.Configuration;
using ReadingJourneyApi.DTOs.V1.User;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.DTOs.V1.Auth;
using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Services;

namespace ReadingJourneyApi.Tests;

public class AuthenticationTests : IDisposable
{
    readonly MongoDbRunner mongo = MongoDbRunner.Start();
    readonly WebApplicationFactory<Program> app;
    readonly HttpClient client;
    readonly IServiceScope scope;
    readonly UserService store;
    readonly IMongoDatabase database;
    const string Root = "/api/v1/auth/";
    static readonly string Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(18));
    public AuthenticationTests()
    {
        var db = database = new MongoClient(mongo.ConnectionString).GetDatabase("test");
        app = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("Auth:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            b.ConfigureServices(s => { var graph = new TestGraph(); s.RemoveAll<IUserRepository>(); s.AddSingleton<IUserRepository>(graph); s.RemoveAll<IGraphInitializer>(); s.AddSingleton<IGraphInitializer>(graph); s.RemoveAll<IMongoDatabase>(); s.AddSingleton(db); });
        });
        client = app.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        scope = app.Services.CreateScope(); store = scope.ServiceProvider.GetRequiredService<UserService>();
    }
    public void Dispose() { scope.Dispose(); client.Dispose(); app.Dispose(); mongo.Dispose(); }
    static string Cookie(HttpResponseMessage r, string key) => r.Headers.GetValues("Set-Cookie").Last(v => v.StartsWith(key + "=")).Split(';')[0].Split('=', 2)[1];
    async Task Seed()
    {
        var r = await client.GetAsync(Root + "xsrf");
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        Assert.Contains("default-src 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
        client.DefaultRequestHeaders.Add("X-RJ-XSRF-TOKEN", Cookie(r, "RJ-XSRF-TOKEN"));
    }
    Task<HttpResponseMessage> Post(string path, object? body = null) => client.PostAsJsonAsync(Root + path, body ?? new { });
    Task<HttpResponseMessage> Login(bool remember = false) => Post("login", new { mail = "A@example.org", password = Password, rememberMe = remember });
    [Fact]
    public async Task RegistrationRequiresXsrfValidatesInputAndKeepsExistingAccounts()
    {
        var data = new { name = " Alex ", mail = "A@example.org", password = Password };
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("register", data)).StatusCode);
        await Seed();
        Assert.Equal(HttpStatusCode.NotFound, (await Post("unknown")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("register", data with { password = "short" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("register", data with { name = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("register", data with { mail = "invalid" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post("register", data)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("check")).StatusCode);
        var duplicate = data with { name = "Other", mail = "a@example.org", password = Secrets.Token() };
        Assert.Equal(HttpStatusCode.NoContent, (await Post("register", duplicate)).StatusCode);
        Assert.Equal(1, await database.GetCollection<Credential>("credentials").CountDocumentsAsync(_ => true));
        var login = await Login();
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var profile = (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!.User!;
        var settings = await database.GetCollection<UserSettings>("userSettings").Find(_ => true).SingleAsync();
        Assert.Equal(profile.Id, settings.UserId);
        Assert.Equal(BookView.Card, settings.BookView);
        Assert.Equal(Theme.Dark, settings.Theme);
        Assert.Equal("Alex", profile.Name);
        Assert.Equal("a@example.org", profile.Mail);
        Assert.False(profile.MfaActive);
    }

    [Fact]
    public async Task SettingsArePrivateValidatedAndRestoredAcrossSessions()
    {
        await Seed();
        const string path = "/api/v1/users/me/settings";
        var change = new { bookView = BookView.List };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PatchAsJsonAsync(path, change)).StatusCode);
        await store.Create("Alex", "a@example.org", Password, null);
        await store.Create("Other", "other@example.org", Password, null);
        var login = (await (await Login()).Content.ReadFromJsonAsync<AuthResponseDto>())!;
        Assert.Equal(new UserSettingsDto(BookView.Card, Theme.Dark), login.Settings);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PatchAsJsonAsync(path, change)).StatusCode);
        var light = new { theme = Theme.Light };
        Assert.Equal(HttpStatusCode.NoContent, (await client.PatchAsJsonAsync(path, light)).StatusCode);
        foreach (object invalid in new object[] { new { }, new { theme = -1 }, new { bookView = 3 } })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync(path, invalid)).StatusCode);
        }

        UserSettingsDto expected = new(BookView.List, Theme.Light);
        var check = await (await Post("check")).Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.Equal(expected, check!.Settings);
        await Post("logout");
        var restored = await (await Login(true)).Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.Equal(expected, restored!.Settings);
        var renewed = await (await Post("check")).Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.Equal(expected, renewed!.Settings);
        var data = database.GetCollection<UserSettings>("userSettings");
        Assert.Equal(2, await data.CountDocumentsAsync(_ => true));
        Guid id = login.User!.Id;
        var other = await data.Find(x => x.UserId != id).SingleAsync();
        Assert.Equal(BookView.Card, other.BookView);
        Assert.Equal(Theme.Dark, other.Theme);
    }

    [Fact]
    public async Task MissingSettingsFallBackAndFirstChangeCreatesCompleteDocument()
    {
        await Seed();
        await store.Create("Alex", "a@example.org", Password, null);
        var data = database.GetCollection<UserSettings>("userSettings");
        await data.DeleteManyAsync(_ => true);
        var login = await (await Login()).Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.Equal(new UserSettingsDto(BookView.Card, Theme.Dark), login!.Settings);
        var result = await client.PatchAsJsonAsync("/api/v1/users/me/settings", new { bookView = BookView.Grid });
        Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
        var saved = await data.Find(_ => true).SingleAsync();
        Assert.Equal(login.User!.Id, saved.UserId);
        Assert.Equal(BookView.Grid, saved.BookView);
        Assert.Equal(Theme.Dark, saved.Theme);
    }

    [Fact]
    public async Task SessionLifecycle()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("check")).StatusCode);
        await Seed();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("check")).StatusCode);

        await store.Create("Alex", "a@example.org", Password, null);
        using var replay = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        var xsrf = await replay.GetAsync(Root + "xsrf");
        replay.DefaultRequestHeaders.Add("X-RJ-XSRF-TOKEN", Cookie(xsrf, "RJ-XSRF-TOKEN"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("login", new { mail = "a@example.org", password = "incorrect" })).StatusCode);
        var doc = await database.GetCollection<MongoDB.Bson.BsonDocument>("credentials").Find(_ => true).SingleAsync();
        Assert.False(doc.Contains("mail") || doc.Contains("name"));
        Assert.Equal(MongoDB.Bson.BsonBinarySubType.UuidStandard, doc["_id"].AsBsonBinaryData.SubType);
        Assert.True(doc["createdAt"].IsInt64);
        Assert.True(doc["updatedAt"].IsInt64);
        var r = await Login(true);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("authenticated", await r.Content.ReadAsStringAsync());
        var original = Cookie(r, AuthCookies.Refresh);
        var raw = await database.GetCollection<MongoDB.Bson.BsonDocument>("sessions").Find(_ => true).SingleAsync();
        Assert.Equal(raw["expiresAt"].AsInt64, raw["purgeAt"].AsBsonDateTime.MillisecondsSinceEpoch);
        Assert.NotEqual(original, raw["refreshHash"].AsString);
        Assert.DoesNotContain("passwordHash", await r.Content.ReadAsStringAsync());
        Assert.Contains(r.Headers.GetValues("Set-Cookie"), h => h.StartsWith(AuthCookies.Access + "=") && h.Contains("httponly") && h.Contains("secure") && h.Contains("expires="));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/users/me")).StatusCode);
        var check = await Post("check");
        Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        Assert.NotEqual(original, Cookie(check, AuthCookies.Refresh));

        replay.DefaultRequestHeaders.Add("Cookie", "RJ-CSRF=" + Cookie(xsrf, "RJ-CSRF") + "; " + AuthCookies.Refresh + "=" + original + "; " + AuthCookies.Access + "=" + Cookie(r, AuthCookies.Access));
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.PostAsJsonAsync(Root + "refresh", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await replay.GetAsync("/api/v1/users/me")).StatusCode);
        var refreshed = await Post("refresh");
        Assert.Equal(HttpStatusCode.NoContent, refreshed.StatusCode);
        Assert.NotEqual(Cookie(check, AuthCookies.Refresh), Cookie(refreshed, AuthCookies.Refresh));
        Assert.Equal(HttpStatusCode.NoContent, (await Post("logout")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.GetAsync("/api/v1/users/me")).StatusCode);
        Assert.Equal(0, await database.GetCollection<Session>("sessions").CountDocumentsAsync(_ => true));
    }
    [Fact]
    public async Task EnablingMfaRequiresPasswordAndConfirmedEnrollmentAndRevokesSessions()
    {
        await Seed();
        await store.Create("Alex", "a@example.org", Password, null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("mfa/prepare")).StatusCode);
        await Login();
        var response = await Post("mfa/prepare");
        Assert.True(response.Headers.CacheControl!.NoStore);
        var setup = (await response.Content.ReadFromJsonAsync<EnrollmentDto>())!;
        Totp totp = new(Base32Encoding.ToBytes(setup.Secret));
        var input = new MfaChangeDto(true, Password, totp.ComputeTotp(), setup.Ticket);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("mfa/configure", input with { Ticket = "invalid" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("mfa/configure", input with { Password = "invalid" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("mfa/configure", input with { Code = "bad" })).StatusCode);
        Assert.Equal(0, await database.GetCollection<MfaConfig>("mfaConfigs").CountDocumentsAsync(_ => true));
        Assert.Equal(HttpStatusCode.NoContent, (await Post("mfa/configure", input)).StatusCode);
        Assert.Equal(0, await database.GetCollection<Session>("sessions").CountDocumentsAsync(_ => true));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("refresh")).StatusCode);
        Assert.Contains("mfaRequired", await (await Login()).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("mfa/verify", new { input.Code })).StatusCode);
    }

    [Fact]
    public async Task DisablingMfaRequiresFreshCodeAndPassword()
    {
        await Seed();
        byte[] key = RandomNumberGenerator.GetBytes(20);
        await store.Create("Alex", "a@example.org", Password, Base32Encoding.ToString(key));
        Totp totp = new(key);
        await Login();
        DateTime now = DateTime.UtcNow;
        string code = totp.ComputeTotp(now);
        Assert.Equal(HttpStatusCode.OK, (await Post("mfa/verify", new { code })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post("mfa/prepare")).StatusCode);
        var input = new MfaChangeDto(false, Password, code, null);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("mfa/configure", input)).StatusCode);
        input = input with { Code = totp.ComputeTotp(now.AddSeconds(30)) };
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("mfa/configure", input with { Password = "invalid" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post("mfa/configure", input)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("refresh")).StatusCode);
        Assert.Contains("authenticated", await (await Login()).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ChallengeAndReplay()
    {
        await Seed();
        var key = RandomNumberGenerator.GetBytes(20);
        await store.Create("Alex", "a@example.org", Password, Base32Encoding.ToString(key));
        Assert.Contains("mfaRequired", await (await Login()).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post("mfa/cancel")).StatusCode);
        var code = new Totp(key).ComputeTotp();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("mfa/verify", new { code })).StatusCode);
        await Login();
        var r = await Post("mfa/verify", new { code });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var verified = await r.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.Equal(new UserSettingsDto(BookView.Card, Theme.Dark), verified!.Settings);
        Assert.DoesNotContain("expires=", r.Headers.GetValues("Set-Cookie").Last(h => h.StartsWith(AuthCookies.Refresh + "=")));
        await Post("logout"); await Login();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("mfa/verify", new { code })).StatusCode);
    }
    [Fact]
    public async Task PasswordHistoryAndRevocation()
    {
        await Seed(); await store.Create("Alex", "a@example.org", Password, null);
        await Login();
        var next = Secrets.Token();
        Assert.Equal(HttpStatusCode.NoContent, (await Post("password", new { currentPassword = Password, newPassword = next })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("refresh")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login()).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post("login", new { mail = "a@example.org", password = next })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("password", new { currentPassword = next, newPassword = Password })).StatusCode);
    }
    [Fact]
    public async Task LegacyIdsStopStartup()
    {
        var data = database.GetCollection<MongoDB.Bson.BsonDocument>("credentials");
        await data.InsertOneAsync(new MongoDB.Bson.BsonDocument("_id", "legacy"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<MongoInitializer>().Initialize(default));
        Assert.Equal(1, await data.CountDocumentsAsync(_ => true));
    }
    [Fact]
    public void AbsoluteLimit()
    {
        var now = Timestamp.Now; var settings = new SessionOptions();
        Assert.Equal(now + 1800000L, settings.Deadline(now, false, now + 43200000L));
        Assert.Equal(now + 2592000000L, settings.Deadline(now, true, now + 7776000000L));
        Assert.Equal(now + 5000L, settings.Deadline(now, true, now + 5000L));
    }
}
