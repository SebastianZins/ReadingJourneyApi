public static class Timestamp
{
    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public static long At(this TimeProvider clock) => clock.GetUtcNow().ToUnixTimeMilliseconds();
    public static DateTime Utc(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;
}
