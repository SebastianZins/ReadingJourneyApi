namespace ReadingJourneyApi.Middleware;

public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        IHeaderDictionary h = ctx.Response.Headers;
        h.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
        h.XContentTypeOptions = "nosniff"; h.XFrameOptions = "DENY";
        h["Referrer-Policy"] = "no-referrer"; h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
        h["Cross-Origin-Resource-Policy"] = "same-origin"; h["Cross-Origin-Opener-Policy"] = "same-origin";
        h.CacheControl = "no-store";

        await next(ctx);
    }
}
