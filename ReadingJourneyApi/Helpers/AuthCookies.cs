using ReadingJourneyApi.Models.Internal;

namespace ReadingJourneyApi.Helpers;

public static class AuthCookies
{
    public const string Access = "RJ-ACCESS", Refresh = "RJ-REFRESH", Mfa = "RJ-MFA";
    private const string Path = "/api/v1/auth";
    private static CookieOptions Options(string path, long? expires = null)
    {
        return new() { Path = path, HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Expires = expires.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(expires.Value) : null, IsEssential = true };
    }

    public static SessionInput Read(HttpContext ctx)
    {
        return new(ctx.Request.Cookies[Refresh], Guid.TryParse(ctx.User.FindFirst("sid")?.Value, out Guid id) ? id : null, ctx.Request.Cookies[Mfa]);
    }

    public static void Cancel(HttpResponse r)
    {
        r.Cookies.Delete(Mfa, Options(Path));
    }

    public static void Clear(HttpResponse r)
    {
        r.Cookies.Delete(Access, Options("/api/v1"));
        r.Cookies.Delete(Refresh, Options(Path));
        Cancel(r);
    }
    public static void Write(HttpResponse r, Grant grant)
    {
        if (grant.Challenge != null)
        {
            Clear(r);
            r.Cookies.Append(Mfa, grant.Challenge, Options(Path, grant.ChallengeExpiry));
        }
        else if (grant.Access != null)
        {
            r.Cookies.Append(Access, grant.Access, Options("/api/v1", grant.AccessExpiry));
            r.Cookies.Append(Refresh, grant.Refresh!, Options(Path, grant.RefreshExpiry));
            Cancel(r);
        }
    }
}
