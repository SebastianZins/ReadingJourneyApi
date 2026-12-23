using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;
using ReadingJourneyApi.Extensions;

namespace ReadingJourneyApi.Tests;

public class DevelopmentCorsTests
{
    [Theory]
    [InlineData("http://localhost:4200", true)]
    [InlineData("http://localhost:4201", false)]
    public async Task AllowsCredentialedPreflightOnlyFromAngularOrigin(string origin, bool allowed)
    {
        const string path = "/api/v1/auth/check";
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Services.AddSecurity(builder.Configuration, local: true);
        await using var app = builder.Build();
        app.UseSecurity(local: true);
        app.MapPost(path, () => "");
        await app.StartAsync();

        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type,x-rj-xsrf-token");

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Credentials"));
        if (allowed)
        {
            Assert.Equal(origin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
            Assert.Equal("true", response.Headers.GetValues("Access-Control-Allow-Credentials").Single());
        }
    }
}
