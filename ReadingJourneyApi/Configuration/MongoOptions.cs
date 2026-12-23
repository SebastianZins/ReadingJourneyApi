namespace ReadingJourneyApi.Configuration;

public sealed class MongoOptions
{
    public required string Host { get; init; }
    public int Port { get; init; }
    public required string Username { get; init; }
    public required string Password { get; init; }
    public required string Database { get; init; }
    public required string AuthSource { get; init; }
    public bool Tls { get; init; }
}
