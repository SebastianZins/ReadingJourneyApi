namespace ReadingJourneyApi.Helpers;

public static class Timestamp
{
    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public static long At(this TimeProvider clock)
    {
        return clock.GetUtcNow().ToUnixTimeMilliseconds();
    }

    public static DateTime Utc(long ms)
    {
        return DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;
    }
}
