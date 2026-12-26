using ReadingJourneyApi.DTOs.V1.BookSearch;
using ReadingJourneyApi.Mappings;
using ReadingJourneyApi.Models.BookSearch;
using ReadingJourneyApi.Services;

namespace ReadingJourneyApi.Controllers.V1;

[ApiVersion("1.0")]
[Authorize]
[ApiController]
[Route("api/v{version:apiVersion}/search")]
public sealed class BookSearchController(GoogleBooksService googleBooksService) : ControllerBase
{
    [HttpPost("search")]
    public async Task<ActionResult<BookSearchResultDto>> SearchBooksAsync(
        CancellationToken ct,
        [FromBody] BookSearchQueryDto request
    )
    {
        BookSearchQuery query = request.FromDto();
        BookSearchResultDto results = await googleBooksService.SearchBooksAsync(User, query, ct);
        return Ok(results);
    }

    [HttpGet("details")]
    public async Task<ActionResult<BookSearchItemDto>> GetBookDetailsByIdAsync(
        CancellationToken ct,
        [FromQuery] string id
    )
    {
        if (!id.StartsWith("G::", StringComparison.Ordinal))
        {
            return Ok(null);
        }

        string volumeId = id[3..];
        if (string.IsNullOrWhiteSpace(volumeId) || volumeId is "." or "..")
        {
            return Ok(null);
        }

        BookSearchItemDto? result = await googleBooksService.GetBookDetailsByIdAsync(
            volumeId,
            ct,
            User
        );
        return Ok(result);
    }
}
