namespace ReadingJourneyApi.Configuration;

public sealed class MfaOptions
{
    public int ChallengeMinutes { get; init; } = 5;
    public int MaxAttempts { get; init; } = 5;
}
