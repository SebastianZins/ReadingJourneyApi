using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using ReadingJourneyApi.Middleware;

namespace ReadingJourneyApi.Tests;

public class LoggingTests
{
    private sealed class Capture : ILogger<ExceptionMiddleware>
    {
        public readonly List<string> Lines = [];
        public IDisposable? BeginScope<T>(T state) where T : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<T>(LogLevel level, EventId id, T state, Exception? ex, Func<T, Exception?, string> format)
            => Lines.Add(format(state, ex));
    }

    private static Task ThrowFromService(HttpContext ctx) =>
        throw new TimeoutException("sensitive-example", new InvalidOperationException("private-value"));

    [Fact]
    public async Task ServerLogsThrowSiteAndTraceWithoutSecrets()
    {
        using var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        using var stream = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = stream;
        context.Request.QueryString = new QueryString("?password=sensitive-example");
        var log = new Capture();
        await new ExceptionMiddleware(ThrowFromService, log).InvokeAsync(context);
        var line = Assert.Single(log.Lines);
        Assert.Contains(nameof(ThrowFromService), line);
        Assert.Contains(nameof(InvalidOperationException), line);
        Assert.Contains(context.TraceIdentifier, line);
        Assert.DoesNotContain("sensitive-example", line);
        Assert.DoesNotContain("private-value", line);
        Assert.Equal(503, context.Response.StatusCode);
        var json = System.Text.Encoding.UTF8.GetString(stream.ToArray());
        Assert.Contains(context.TraceIdentifier, json);
        Assert.DoesNotContain(nameof(ThrowFromService), json);
        Assert.DoesNotContain("sensitive-example", json);
    }

    [Fact]
    public async Task UnauthorizedResponseIsLoggedEvenWithoutAnException()
    {
        var ctx = new DefaultHttpContext();
        var log = new Capture();
        await new ExceptionMiddleware(c => { c.Response.StatusCode = 401; return Task.CompletedTask; }, log).InvokeAsync(ctx);
        var line = Assert.Single(log.Lines);
        Assert.Contains("401", line);
        Assert.Contains(ctx.Response.Headers["X-Trace-Id"].ToString(), line);
    }
}
