[ApiVersion("1.0")]
[Authorize]
[ApiController]
[Route("api/v{version:apiVersion}/search")]
public sealed class BookSearchController(GoogleBooksService googleBooksService) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<BookSearchResultDto>> SearchBooksAsync(
        CancellationToken ct,
        [FromBody] BookSearchQueryDto request
    )
    {
        BookSearchQuery query = request.FromDto();
        BookSearchResultDto results = await googleBooksService.SearchBooksAsync(query, ct);
        return Ok(results);
    }
}
