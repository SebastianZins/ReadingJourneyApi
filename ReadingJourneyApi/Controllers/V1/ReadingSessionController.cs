using ReadingJourneyApi.DTOs.V1.User;
using ReadingJourneyApi.Services;
using ReadingJourneyApi.Utils;

namespace ReadingJourneyApi.Controllers.V1;

[ApiVersion("1.0")]
[Authorize]
[ApiController]
[Route("api/v{version:apiVersion}/readingSession")]
public sealed class ReadingSessionController(ReadingSessionService readingSessionService)
    : ControllerBase
{
    [HttpGet("me")]
    public async Task Me(CancellationToken ct) { }
}
