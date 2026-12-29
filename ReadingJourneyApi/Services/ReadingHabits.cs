namespace ReadingJourneyApi.Services;

public sealed record Activity(int Sessions, double Pages, long Milliseconds);
public sealed record ReadingDay(DateOnly Date, Activity Activity);
public sealed record HourActivity(int Weekday, int Hour, Activity Activity);
public sealed record DayEntry(string BookId, string Title, long Start, long End, double Pages, bool Continued, bool Continues);
public sealed record SessionSummary(
    int Count, double MeanTime, double MedianTime, double MeanPages, double MedianPages, int[] Histogram
);
public sealed record ReadingHabits(
    DateOnly Start, DateOnly End, ReadingDay[] Calendar, HourActivity[] Hours,
    int Streak, int Longest, SessionSummary Summary
);

internal sealed class HabitAccumulator(TimeZoneInfo zone)
{
    private readonly Dictionary<(int Weekday, int Hour), Activity> hours = [];
    private readonly Dictionary<DateOnly, int> starts = [];

    public void Add(DateOnly date, long from, long to, double pages, bool startsHere)
    {
        if (startsHere)
            starts[date] = starts.GetValueOrDefault(date) + 1;
        int weekday = ((int)date.DayOfWeek + 6) % 7;
        long cursor = from;
        do
        {
            DateTimeOffset local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(cursor), zone);
            long remaining = 3600000 - (long)local.TimeOfDay.TotalMilliseconds % 3600000;
            long next = Math.Min(to, cursor + remaining);
            double share = from == to ? pages : pages * (next - cursor) / (to - from);
            var key = (weekday, local.Hour);
            Activity value = hours.GetValueOrDefault(key) ?? new(0, 0, 0);
            hours[key] = new(
                value.Sessions + (startsHere && cursor == from ? 1 : 0),
                value.Pages + share,
                value.Milliseconds + next - cursor
            );
            cursor = next;
        } while (cursor < to);
    }

    public ReadingHabits Result(
        DateOnly start, DateOnly end, DateOnly today, List<ReadingRecord> days, List<ReadingRecord> sessions
    )
    {
        int streak = 0, longest = 0;
        DateOnly? last = null;
        foreach (ReadingRecord day in days)
        {
            streak = last?.DayNumber == day.Date.DayNumber - 1 ? streak + 1 : 1;
            longest = Math.Max(longest, streak);
            last = day.Date;
        }
        // Today's reading can still happen. Closed periods require activity on the final day.
        if (last?.DayNumber < end.DayNumber - (end == today ? 1 : 0))
            streak = 0;

        int[] limits = [10, 20, 30, 45, 60, 90];
        int[] histogram = new int[limits.Length + 1];
        foreach (ReadingRecord row in sessions)
            histogram[limits.Count(limit => row.Milliseconds >= limit * 60000L)]++;
        double[] durations = sessions.Select(x => (double)x.Milliseconds).Order().ToArray();
        double[] pages = sessions.Select(x => x.Pages).Order().ToArray();
        return new(
            start, end,
            days.Select(x => new ReadingDay(x.Date, new(starts.GetValueOrDefault(x.Date), x.Pages, x.Milliseconds))).ToArray(),
            hours.Select(x => new HourActivity(x.Key.Weekday, x.Key.Hour, x.Value)).ToArray(),
            streak, longest,
            new(sessions.Count, durations.DefaultIfEmpty().Average(), Median(durations),
                pages.DefaultIfEmpty().Average(), Median(pages), histogram)
        );
    }

    private static double Median(double[] sorted) => sorted.Length == 0 ? 0
        : (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
}
