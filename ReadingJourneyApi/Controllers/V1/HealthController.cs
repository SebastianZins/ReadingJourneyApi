using ReadingJourneyApi.Services;

namespace ReadingJourneyApi.Controllers.V1;

[ApiVersion("1.0")]
[Authorize]
[ApiController]
[Route("api/v{version:apiVersion}/health")]
public sealed class HealthController(UserService users) : ControllerBase
{
    [HttpGet("graph")]
    public async Task<IActionResult> Graph(CancellationToken ct)
    {
        await users.CheckGraph(ct);
        return NoContent();
    }
}
