namespace ReadingJourneyApi.Configuration;

public sealed class SessionOptions
{
    public int AccessMinutes { get; init; } = 15;
    public int IdleMinutes { get; init; } = 30;
    public int MaximumHours { get; init; } = 12;
    public int RememberIdleDays { get; init; } = 30;
    public int RememberMaximumDays { get; init; } = 90;
    public long Limit(long now, bool remember)
    {
        return now + (long)(remember ? TimeSpan.FromDays(RememberMaximumDays) : TimeSpan.FromHours(MaximumHours)).TotalMilliseconds;
    }

    public long Deadline(long now, bool remember, long limit)
    {
        return Math.Min(limit, now + (long)(remember ? TimeSpan.FromDays(RememberIdleDays) : TimeSpan.FromMinutes(IdleMinutes)).TotalMilliseconds);
    }
}
