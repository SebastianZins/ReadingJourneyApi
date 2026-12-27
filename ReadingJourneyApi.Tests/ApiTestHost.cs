using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Xml.Linq;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using ReadingJourneyApi.Controllers.V1;
using ReadingJourneyApi.Extensions;
using ReadingJourneyApi.Interfaces.Database;
using Xunit;

namespace ReadingJourneyApi.Tests;

internal static class ApiTestHost
{
    internal const string TestScheme = "LibraryTest";
    internal static readonly Guid OwnerId = Guid.NewGuid();

    internal static async Task<WebApplication> StartApi(
        GraphTestExecutor graph,
        IMongoDatabase database,
        Action<IServiceCollection>? configureServices = null
    )
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = "Development",
                ApplicationName = typeof(LibraryController).Assembly.GetName().Name!,
            }
        );
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole();
        builder.WebHost.UseTestServer();
        new Startup(builder.Configuration, builder.Environment).ConfigureServices(builder.Services);
        builder.Services.AddSingleton<IGraphExecutor>(graph);
        builder.Services.RemoveAll<IMongoDatabase>();
        builder.Services.AddSingleton(database);
        builder.Services.Configure<KeyManagementOptions>(options =>
            options.XmlRepository = new InMemoryKeyRepository()
        );
        builder
            .Services.AddAuthentication(TestScheme)
            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestScheme, _ =>
            { });
        configureServices?.Invoke(builder.Services);
        var app = builder.Build();
        app.UseSecurity(local: true);
        app.MapControllers();
        await app.StartAsync();
        return app;
    }

    internal static async Task AuthenticateWithXsrf(HttpClient client)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(TestScheme);
        using HttpResponseMessage response = await client.GetAsync("/api/v1/auth/xsrf");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        IEnumerable<string> cookies = response.Headers.GetValues("Set-Cookie");
        string csrf = Assert.Single(cookies, cookie => cookie.StartsWith("RJ-CSRF=")).Split(';')[0];
        string xsrf = Assert
            .Single(cookies, cookie => cookie.StartsWith("RJ-XSRF-TOKEN="))
            .Split(';')[0];
        client.DefaultRequestHeaders.Add("Cookie", csrf);
        client.DefaultRequestHeaders.Add("X-RJ-XSRF-TOKEN", xsrf["RJ-XSRF-TOKEN=".Length..]);
    }

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder
    ) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (Request.Headers.Authorization != TestScheme)
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var user = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim("sub", OwnerId.ToString())], TestScheme)
            );
            return Task.FromResult(
                AuthenticateResult.Success(new AuthenticationTicket(user, TestScheme))
            );
        }
    }

    private sealed class InMemoryKeyRepository : IXmlRepository
    {
        private readonly List<XElement> keys = [];

        public IReadOnlyCollection<XElement> GetAllElements() => [.. keys];

        public void StoreElement(XElement element, string friendlyName) =>
            keys.Add(new XElement(element));
    }
}
