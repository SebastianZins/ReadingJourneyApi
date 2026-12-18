[ApiController, Authorize, ApiVersion("1.0"), Route("api/v{version:apiVersion}/health")]
public sealed class HealthController(UserService users) : ControllerBase
{
    [HttpGet("graph")]
    public async Task<IActionResult> Graph(CancellationToken ct) { await users.CheckGraph(ct); return NoContent(); }
}
