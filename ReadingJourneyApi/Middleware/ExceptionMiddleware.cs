public sealed class ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        try { await next(ctx); }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested) { throw; }
        catch (Exception ex) when (!ctx.Response.HasStarted)
        {
            logger.LogError("Request {Trace} failed with {Type}", ctx.TraceIdentifier, ex.GetType().Name);
            var status = ex is TimeoutException ? 503 : 500;
            await Results.Problem(statusCode: status).ExecuteAsync(ctx);
        }
    }
}
