using ReadingJourneyApi.DTOs.V1.User;
using ReadingJourneyApi.Services;
using ReadingJourneyApi.Utils;

namespace ReadingJourneyApi.Controllers.V1;

[ApiVersion("1.0")]
[Authorize]
[ApiController]
[Route("api/v{version:apiVersion}/users")]
public sealed class UserController(UserService users) : ControllerBase
{
    [HttpPatch("me/settings")]
    public async Task<IActionResult> UpdateSettings(
        UpdateUserSettingsDto changes,
        CancellationToken ct
    )
    {
        if (!UserHelper.TryGetUserId(User, out Guid userId))
        {
            return Unauthorized();
        }

        return await users.UpdateSettings(userId, changes, ct) ? NoContent() : BadRequest();
    }

    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct)
    {
        if (!UserHelper.TryGetUserId(User, out Guid userId))
        {
            return Unauthorized();
        }

        UserDto? profile = await users.Profile(userId, ct);
        return profile == null ? Unauthorized() : Ok(profile);
    }
}
