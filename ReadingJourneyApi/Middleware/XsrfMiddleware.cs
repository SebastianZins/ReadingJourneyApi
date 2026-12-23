using Microsoft.AspNetCore.Antiforgery;

namespace ReadingJourneyApi.Middleware;

public sealed class XsrfMiddleware(RequestDelegate next, IWebHostEnvironment env)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        bool local = env.IsDevelopment();
        // Create and validate the antiforgery pair in the same anonymous context, before JWT authentication.
        // It stays valid across login, access-token expiry and refresh.

        IAntiforgery xsrf = ctx.RequestServices.GetRequiredService<IAntiforgery>();
        if (HttpMethods.IsGet(ctx.Request.Method) && ctx.Request.Path == "/api/v1/auth/xsrf")
        {
            AntiforgeryTokenSet pair = xsrf.GetAndStoreTokens(ctx);
            ctx.Response.Cookies.Append("RJ-XSRF-TOKEN", pair.RequestToken!, new() { Secure = ctx.Request.IsHttps || !local, SameSite = SameSiteMode.Strict, HttpOnly = false, Path = "/" });
            ctx.Response.StatusCode = 204; return;
        }
        if (!HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) && !HttpMethods.IsOptions(ctx.Request.Method) && !await xsrf.IsRequestValidAsync(ctx))
        {
            ctx.Response.StatusCode = 400; return;
        }
        await next(ctx);

    }
}
