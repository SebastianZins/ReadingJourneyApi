namespace ReadingJourneyApi.Configuration;

public sealed class MemgraphOptions
{
    public required string BoltUri { get; init; }
    public required string Username { get; init; }
    public required string Password { get; init; }
}
