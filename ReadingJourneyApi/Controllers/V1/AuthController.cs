using ReadingJourneyApi.DTOs.V1.Auth;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Services;
using ReadingJourneyApi.Models.Internal;
using ReadingJourneyApi.Services;
using ReadingJourneyApi.Utils;

namespace ReadingJourneyApi.Controllers.V1;

[ApiVersion("1.0")]
[ApiController]
[Route("api/v{version:apiVersion}/auth")]
public sealed class AuthController(
    IAuthService auth,
    SessionService sessions,
    MfaService mfa,
    UserService users
) : ControllerBase
{
    private SessionInput Input => AuthCookies.Read(HttpContext);

    private IActionResult Respond(Grant? grant, bool empty = false)
    {
        if (grant == null)
        {
            return Unauthorized();
        }

        AuthCookies.Write(Response, grant);
        return empty ? NoContent() : Ok(grant.Response);
    }

    [AllowAnonymous, HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequestDto data, CancellationToken ct)
    {
        return !await users.Register(data, ct)
            ? Problem(statusCode: 400, title: "Registration data rejected")
            : NoContent();
    }

    [AllowAnonymous, HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequestDto data, CancellationToken ct)
    {
        return Respond(await auth.Login(data, Input, ct));
    }

    [Authorize, HttpPost("mfa/prepare")]
    public async Task<IActionResult> PrepareMfa(CancellationToken ct)
    {
        Response.Headers.CacheControl = "private, no-store";
        EnrollmentDto? setup = await mfa.Prepare(UserHelper.GetUserId(User), ct);
        return setup == null ? Conflict() : Ok(setup);
    }

    [Authorize, HttpPost("mfa/configure")]
    public async Task<IActionResult> ConfigureMfa(MfaChangeDto input, CancellationToken ct)
    {
        if (!await mfa.Configure(UserHelper.GetUserId(User), input, ct))
            return BadRequest();
        AuthCookies.Clear(Response);
        return NoContent();
    }

    [AllowAnonymous, HttpPost("mfa/verify")]
    public async Task<IActionResult> Verify(VerifyMfaRequestDto data, CancellationToken ct)
    {
        return Respond(await auth.Verify(data.Code, Input.Challenge, ct));
    }

    [AllowAnonymous, HttpPost("mfa/cancel")]
    public async Task<IActionResult> Cancel(CancellationToken ct)
    {
        await mfa.Cancel(Input.Challenge, ct);
        AuthCookies.Cancel(Response);
        return NoContent();
    }

    [AllowAnonymous, HttpPost("check")]
    public async Task<IActionResult> Check(CancellationToken ct)
    {
        return Respond(await sessions.Renew(Input.Refresh, Input.Sid, true, ct));
    }

    [AllowAnonymous, HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        return Respond(await sessions.Renew(Input.Refresh, Input.Sid, false, ct), true);
    }

    [AllowAnonymous, HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await auth.Logout(Input, ct);
        AuthCookies.Clear(Response);
        return NoContent();
    }

    [Authorize, HttpPost("password")]
    public async Task<IActionResult> Password(PasswordChangeDto input, CancellationToken ct)
    {
        if (!UserHelper.TryGetUserId(User, out Guid userId))
        {
            return Unauthorized();
        }

        if (!await auth.ChangePassword(userId, input, ct))
        {
            return BadRequest(
                new ProblemDetails
                {
                    Status = 400,
                    Title = "Password change rejected",
                    Extensions =
                    {
                        { "errorCode", "PASSWORD_REJECTED" },
                        { "traceId", HttpContext.TraceIdentifier },
                    },
                }
            );
        }

        AuthCookies.Clear(Response);
        return NoContent();
    }
}
