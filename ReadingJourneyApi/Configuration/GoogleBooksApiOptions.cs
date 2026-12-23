namespace ReadingJourneyApi.Configuration;

public sealed class GoogleBooksApiOptions
{
    public required string Url { get; init; }
    public required string Key { get; init; }
}
