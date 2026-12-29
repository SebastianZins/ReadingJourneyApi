using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Services;
using ReadingJourneyApi.Utils;

namespace ReadingJourneyApi.Controllers.V1;

[ApiVersion("1.0")]
[Authorize]
[ApiController]
[Route("api/v{version:apiVersion}/readingSession")]
public sealed class ReadingSessionController(
    ReadingSessionService readingSessionService,
    ReadingWorkflow workflow
) : ControllerBase
{
    /// <summary>Returns the current or most recent session and up to three books in progress.</summary>
    [HttpGet("home")]
    public async Task<ActionResult<ReadingHomeDto>> Home(CancellationToken ct) =>
        Ok(await workflow.HomeAsync(UserHelper.GetUserId(User), ct));

    [HttpGet("statistics")]
    public async Task<ActionResult<StatisticsResult>> Statistics(
        [FromServices] ReadingStatistics statistics,
        [FromServices] TimeProvider clock,
        [FromQuery] string zone,
        [FromQuery] int? year,
        [FromQuery] int? month,
        [FromQuery] int? compare,
        CancellationToken ct
    )
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zone, out TimeZoneInfo? timeZone)
            || year is < 1970 or > 9998 || month is < 1 or > 12 || (month.HasValue && year == null))
            return BadRequest();
        DateTimeOffset today = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timeZone);
        if (year > today.Year || (year == today.Year && month > today.Month) || compare is < 1 or > 120)
            return BadRequest();
        Response.Headers.CacheControl = "private, no-store";
        return Ok(await statistics.GetAsync(UserHelper.GetUserId(User), timeZone, year, month, compare ?? 1, ct));
    }

    [HttpPut("statistics/goals")]
    public async Task<IActionResult> SaveGoals(
        [FromServices] ReadingStatistics statistics,
        [FromQuery] int year,
        [FromQuery] int? month,
        [FromBody] ReadingGoals goals,
        CancellationToken ct
    )
    {
        if (year is < 1970 or > 9998 || month is < 1 or > 12
            || goals.Books is <= 0 || goals.Pages is <= 0 || goals.Minutes is <= 0 or > 1440
            || goals.Days is <= 0 || goals.Days > (month.HasValue ? DateTime.DaysInMonth(year, month.Value)
                : DateTime.IsLeapYear(year) ? 366 : 365))
            return BadRequest();
        await statistics.SaveGoalsAsync(UserHelper.GetUserId(User), year, month, goals, ct);
        return NoContent();
    }

    [HttpGet("statistics/day")]
    public async Task<ActionResult<DayEntry[]>> Day(
        [FromServices] ReadingStatistics statistics,
        [FromQuery] string zone,
        [FromQuery] DateOnly date,
        CancellationToken ct
    )
    {
        if (date.Year is < 1969 or > 9998 || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out TimeZoneInfo? timeZone))
            return BadRequest();
        Response.Headers.CacheControl = "private, no-store";
        return Ok(await statistics.DayAsync(UserHelper.GetUserId(User), timeZone, date, ct));
    }

    [HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] string? bookId, CancellationToken ct) =>
        Ok(await workflow.SummaryAsync(UserHelper.GetUserId(User), bookId, ct));

    [HttpPost("action")]
    public async Task<IActionResult> Change([FromBody] ReadingAction command, CancellationToken ct)
    {
        Guid user = UserHelper.GetUserId(User);
        try
        {
            await ReadingWorkflow.SerializeAsync(
                user,
                () => workflow.ChangeAsync(user, command, CancellationToken.None),
                ct
            );
            return Ok();
        }
        catch (ArgumentException)
        {
            return BadRequest();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (ReadingConflict)
        {
            return Conflict();
        }
        catch (MongoWriteException ex)
            when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return Conflict();
        }
    }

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
        ReadingSessionDto? row = await readingSessionService.GetSessionAsync(ct, User, sessionId);
        if (row?.CycleId != null)
            return await Change(new("delete", row.BookId, row.Id, row.UpdatedAt), ct);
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
        ReadingSessionDto? row = await readingSessionService.GetSessionAsync(ct, User, session.Id);
        if (row?.CycleId != null)
            return await Change(
                new(
                    row.SessionEnd == null ? "stop" : "edit",
                    row.BookId,
                    row.Id,
                    session.UpdatedAt,
                    session.PagesRead,
                    session.SessionStart,
                    session.SessionEnd,
                    ExcludeFromStatistics: session.ExcludeFromStatistics
                ),
                ct
            );
        return (await readingSessionService.UpdateSessionAsync(ct, User, session)) switch
        {
            EUpdateResult.Updated => Ok(),
            EUpdateResult.Conflict => Conflict(),
            _ => NotFound(),
        };
    }
}
