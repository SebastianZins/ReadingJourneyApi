using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Services;

namespace ReadingJourneyApi.Controllers.V1;

[ApiVersion("1.0")]
[Authorize]
[ApiController]
[Route("api/v{version:apiVersion}/readingSession")]
public sealed class ReadingSessionController(ReadingSessionService readingSessionService)
    : ControllerBase
{
    /// <summary>Returns a filtered page of the caller's reading sessions from the JSON query.</summary>
    [HttpPost]
    public async Task<IActionResult> GetSessionsAsync(
        CancellationToken ct,
        [FromBody] GetReadingSessionQueryDto requestData
    )
    {
        List<ReadingSessionDto> sessions = await readingSessionService.GetSessionsAsync(
            ct,
            User,
            requestData
        );
        return Ok(sessions);
    }

    /// <summary>Returns the caller's session by ID, or HTTP 204 when it is absent.</summary>
    [HttpGet]
    public async Task<IActionResult> GetSessionAsync(
        CancellationToken ct,
        [FromQuery] Guid sessionId
    )
    {
        ReadingSessionDto? session = await readingSessionService.GetSessionAsync(
            ct,
            User,
            sessionId
        );
        return Ok(session);
    }

    /// <summary>Deletes the caller's session by ID. The operation also succeeds if the session is absent.</summary>
    [HttpDelete]
    public async Task<IActionResult> DeleteSessionAsync(
        CancellationToken ct,
        [FromQuery] Guid sessionId
    )
    {
        await readingSessionService.DeleteSessionAsync(ct, User, sessionId);
        return Ok();
    }

    /// <summary>Updates reading progress using the supplied version. Returns HTTP 404 for an absent session and HTTP 409 for a stale version.</summary>
    [HttpPatch]
    public async Task<IActionResult> UpdateSessionAsync(
        CancellationToken ct,
        [FromBody] ReadingSessionDto session
    )
    {
        return (await readingSessionService.UpdateSessionAsync(ct, User, session)) switch
        {
            EUpdateResult.Updated => Ok(),
            EUpdateResult.Conflict => Conflict(),
            _ => NotFound(),
        };
    }
}
