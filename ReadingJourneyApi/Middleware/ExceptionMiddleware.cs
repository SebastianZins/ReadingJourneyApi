using System.Diagnostics;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Helpers;

namespace ReadingJourneyApi.Middleware;

public sealed class ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        long start = Stopwatch.GetTimestamp();
        string trace = ctx.TraceIdentifier;
        ctx.Response.Headers["X-Trace-Id"] = trace;
        using IDisposable? scope = logger.BeginScope("TraceId {TraceId}", trace);
        try
        {
            await next(ctx);
        }
        catch (OperationCanceledException ex) when (ctx.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("Client disconnected during {Method} {Route} [{TraceId}]\n{StackTrace}",
                ctx.Request.Method, Route(ctx), trace, ErrorLog.Stack(ex));
            return;
        }
        catch (Exception ex)
        {
            int status = ex switch
            {
                BadHttpRequestException bad => bad.StatusCode,
                TimeoutException or GraphConflictException => StatusCodes.Status503ServiceUnavailable,
                _ => StatusCodes.Status500InternalServerError
            };
            logger.LogError("HTTP {Method} {Route} failed ({StatusCode}, started={Started}) [{TraceId}]\n{StackTrace}",
                ctx.Request.Method, Route(ctx), status, ctx.Response.HasStarted, trace, ErrorLog.Stack(ex));
            if (ctx.Response.HasStarted)
            {
                ctx.Abort();
                return;
            }
            ctx.Response.Headers.Remove("Set-Cookie");
            ctx.Response.ContentLength = null;
            await Results.Problem(statusCode: status,
                extensions: new Dictionary<string, object?> { ["traceId"] = trace }).ExecuteAsync(ctx);
            return;
        }

        // Responses such as Unauthorized() have no exception or throw site.
        int code = ctx.Response.StatusCode;
        if (code < 400)
        {
            return;
        }

        LogLevel level = code >= 500 ? LogLevel.Error : LogLevel.Warning;
        logger.Log(level, "HTTP {Method} {Route} returned {StatusCode} in {DurationMs} ms [{TraceId}]",
            ctx.Request.Method, Route(ctx), code, Stopwatch.GetElapsedTime(start).TotalMilliseconds, trace);
    }

    private static string Route(HttpContext ctx)
    {
        return (ctx.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "(no matching route)";
    }
}
