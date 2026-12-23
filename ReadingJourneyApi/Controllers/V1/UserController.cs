using ReadingJourneyApi.DTOs.V1.User;
using ReadingJourneyApi.Services;

namespace ReadingJourneyApi.Controllers.V1;

[ApiVersion("1.0")]
[Authorize]
[ApiController]
[Route("api/v{version:apiVersion}/users")]
public sealed class UserController(UserService users) : ControllerBase
{
    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct)
    {
        UserDto? profile = await users.Profile(Guid.Parse(User.FindFirst("sub")!.Value), ct);
        return profile == null ? Unauthorized() : Ok(profile);
    }
}
