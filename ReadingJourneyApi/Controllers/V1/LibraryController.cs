using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Services;

namespace ReadingJourneyApi.Controllers.V1;

[ApiVersion("1.0")]
[Authorize]
[ApiController]
[Route("api/v{version:apiVersion}/library")]
public sealed class LibraryController(LibraryService libraryService) : ControllerBase
{
    /// <summary>Returns a filtered page of the caller's library.</summary>
    [HttpPost("books")]
    public async Task<ActionResult> GetLibraryItemsAsync(
        CancellationToken ct,
        [FromBody] GetLibraryItemsQueryDto requestData
    )
    {
        List<LibraryItemDto> books = await libraryService.GetLibraryItemsAsync(
            User,
            ct,
            requestData
        );
        return Ok(books);
    }

    /// <summary>Returns a page of entries matching the supplied internal IDs.</summary>
    [HttpPost("books/id")]
    public async Task<ActionResult> GetLibraryItemsByIdsAsync(
        CancellationToken ct,
        [FromBody] GetLibraryItemsQueryDto requestData
    )
    {
        List<LibraryItemDto> books = await libraryService.GetLibraryItemsByIdsAsync(
            User,
            ct,
            requestData
        );
        return Ok(books);
    }

    /// <summary>Returns a page of entries matching the supplied provider book IDs.</summary>
    [HttpPost("books/bookId")]
    public async Task<ActionResult> GetLibraryItemsByBooksIdsAsync(
        CancellationToken ct,
        [FromBody] GetLibraryItemsQueryDto requestData
    )
    {
        List<LibraryItemDto> books = await libraryService.GetLibraryItemsByBookIdsAsync(
            User,
            ct,
            requestData
        );
        return Ok(books);
    }

    /// <summary>Returns the caller's entry by internal ID, or HTTP 204 when it is absent.</summary>
    [HttpGet("book/id")]
    public async Task<ActionResult> GetLibraryItemByIdAsync(
        CancellationToken ct,
        [FromQuery] Guid id
    )
    {
        LibraryItemDto? book = await libraryService.GetLibraryItemByIdAsync(User, id, ct);
        return Ok(book);
    }

    /// <summary>Returns the caller's entry by provider book ID, or HTTP 204 when it is absent.</summary>
    [HttpGet("book/bookId")]
    public async Task<ActionResult> GetLibraryItemByBookIdAsync(
        CancellationToken ct,
        [FromQuery] string bookId
    )
    {
        LibraryItemDto? book = await libraryService.GetLibraryItemByBookIdAsync(User, bookId, ct);
        return Ok(book);
    }

    /// <summary>Creates or replaces an entry in the caller's library.</summary>
    [HttpPost("book")]
    public async Task<ActionResult> AddToLibraryAsync(
        CancellationToken ct,
        [FromBody] LibraryItemDto item
    )
    {
        await libraryService.AddToLibraryAsync(User, item, ct);
        return Ok();
    }

    /// <summary>Permanently removes the entry and its reading sessions by internal ID.</summary>
    [HttpDelete("remove/id")]
    public async Task<ActionResult> RemoveFromLibraryByIdAsync(
        CancellationToken ct,
        [FromQuery] Guid id
    )
    {
        await libraryService.RemoveFromLibraryByIdAsync(User, id, ct);
        return Ok();
    }

    /// <summary>Permanently removes the entry identified by its provider ID and deletes its reading sessions.</summary>
    [HttpDelete("remove/bookId")]
    public async Task<ActionResult> RemoveFromLibraryByBookIdAsync(
        CancellationToken ct,
        [FromQuery] string bookId
    )
    {
        await libraryService.RemoveFromLibraryByBookIdAsync(User, bookId, ct);
        return Ok();
    }

    /// <summary>Hides the entry while retaining its reading sessions.</summary>
    [HttpDelete("hide")]
    public async Task<ActionResult> HideFromLibraryAsync(CancellationToken ct, [FromQuery] Guid id)
    {
        await libraryService.HideFromLibraryAsync(User, id, ct);
        return Ok();
    }

    /// <summary>Makes a hidden library entry visible again.</summary>
    [HttpPatch("show")]
    public async Task<ActionResult> ShowInLibraryAsync(CancellationToken ct, [FromQuery] Guid id)
    {
        await libraryService.ShowInLibraryAsync(User, id, ct);
        return Ok();
    }

    /// <summary>Replaces the caller's comment on a library entry.</summary>
    [HttpPatch("comment")]
    public async Task<ActionResult> UpdateCommentAsync(
        CancellationToken ct,
        [FromQuery] Guid id,
        [FromQuery] string comment
    )
    {
        await libraryService.UpdateCommentAsync(User, id, comment, ct);
        return Ok();
    }

    /// <summary>Sets the caller's rating on a library entry.</summary>
    [HttpPatch("rating")]
    public async Task<ActionResult> UpdateRatingAsync(
        CancellationToken ct,
        [FromQuery] Guid id,
        [FromQuery] int rating
    )
    {
        await libraryService.UpdateRatingAsync(User, id, rating, ct);
        return Ok();
    }
}
