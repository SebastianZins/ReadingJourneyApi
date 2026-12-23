namespace ReadingJourneyApi.Configuration;

public sealed class PasswordPolicy
{
    public int HistoryCount { get; init; } = 5;
    public int MinimumLength { get; init; } = 15;
    public int MaximumLength { get; init; } = 256;
}
