using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Models.Memgraph.Relationships;

namespace ReadingJourneyApi.Services;

public sealed record StatisticsPoint(double Pages, long Milliseconds, double Books, double? Speed);
public sealed record ReadingRecord(DateOnly Date, string? Title, double Pages, long Milliseconds, double? Speed);
public sealed record ReadingRecords(ReadingRecord? Pages, ReadingRecord? Duration, ReadingRecord? Speed);
public sealed record StatisticsPeriod(
    StatisticsPoint Total, int Finished, int Titles, int Untracked, int UnknownLengths,
    int FirstYear, int? FirstMonth, double? PerReadingDay, double? PerCalendarDay,
    StatisticsPoint[] Points, ReadingRecords Sessions, ReadingRecords Days, ReadingHabits? Habits,
    ReadingProfile Profile
);
public sealed record StatisticsResult(StatisticsPeriod Current, StatisticsPeriod? Previous, ReadingGoals? Goals = null);

public sealed class ReadingStatistics(MongoContext db, ILibraryRepository library, TimeProvider clock)
{
    public async Task<StatisticsResult> GetAsync(
        Guid user, TimeZoneInfo zone, int? year, int? month, int comparison, CancellationToken ct
    )
    {
        var entries = await library.GetLibraryItemsAsync(ct, user, orderBy: null);
        var cycles = await db.Collection<ReadingCycle>("readingCycles")
            .Find(x => x.UserId == user)
            .ToListAsync(ct);
        var sessions = await db.Collection<ReadingSession>("readingSessions")
            .Find(x => x.UserId == user && x.SessionEnd != null)
            .ToListAsync(ct);
        var result = Calculate(entries, cycles, sessions, zone, clock.GetUtcNow(), year, month, comparison);
        if (year == null)
            return result;
        UserSettings? settings = await db.UserSettings.Find(x => x.UserId == user).FirstOrDefaultAsync(ct);
        return result with { Goals = settings?.ReadingGoals.GetValueOrDefault(GoalKey(year.Value, month)) };
    }

    private static string GoalKey(int year, int? month) => $"{year:D4}-{month ?? 0:D2}";

    public Task SaveGoalsAsync(Guid user, int year, int? month, ReadingGoals goals, CancellationToken ct)
    {
        string path = "readingGoals." + GoalKey(year, month);
        var update = Builders<UserSettings>.Update;
        UpdateDefinition<UserSettings> change = goals == new ReadingGoals()
            ? update.Unset(path) : update.Set(path, goals);
        return db.UserSettings.UpdateOneAsync(x => x.UserId == user, change,
            new UpdateOptions { IsUpsert = true }, ct);
    }

    private static long Midnight(DateOnly day, TimeZoneInfo zone)
    {
        DateTime local = day.ToDateTime(TimeOnly.MinValue);
        while (zone.IsInvalidTime(local))
            local = local.AddMinutes(1);
        TimeSpan offset = zone.IsAmbiguousTime(local)
            ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUnixTimeMilliseconds();
    }

    public async Task<DayEntry[]> DayAsync(Guid user, TimeZoneInfo zone, DateOnly day, CancellationToken ct)
    {
        long from = Midnight(day, zone);
        long to = Midnight(day.AddDays(1), zone);
        var rows = await db.Collection<ReadingSession>("readingSessions")
            .Find(x => x.UserId == user && !x.ExcludeFromStatistics && x.SessionStart < to
                && x.SessionEnd != null && x.SessionEnd >= from)
            .SortBy(x => x.SessionStart)
            .ToListAsync(ct);
        if (rows.Count == 0)
            return [];
        var entries = await library.GetLibraryItemsAsync(
            ct, user, orderBy: null, ids: rows.Select(x => x.BookId).Distinct().ToList()
        );
        var titles = entries.ToDictionary(x => x.Item1.BookId, x => x.Item1.Title);
        List<DayEntry> result = [];
        foreach (ReadingSession row in rows)
        {
            long stop = row.SessionEnd!.Value;
            if (stop < row.SessionStart || (stop == from && row.SessionStart < from))
                continue;
            long start = Math.Max(from, row.SessionStart);
            long end = Math.Min(to, stop);
            double ratio = stop == row.SessionStart ? 1 : (end - start) / (double)(stop - row.SessionStart);
            result.Add(new(row.BookId, titles.GetValueOrDefault(row.BookId) ?? "", start, end,
                Math.Max(0, row.PagesRead) * ratio, row.SessionStart < from, stop > to));
        }
        return result.ToArray();
    }

    private sealed class Bucket
    {
        public double Pages;
        public double TimedPages;
        public long Duration;
        public double Books;
        public double? Speed => Duration > 0 ? TimedPages * 3600000 / Duration : null;
        public StatisticsPoint Point => new(Pages, Duration, Books, Speed);

        public void Add(double pages, long duration, double books)
        {
            Pages += pages;
            Duration += duration;
            Books += books;
            if (duration > 0)
                TimedPages += pages;
        }
    }

    private sealed class Period(DateOnly? start, DateOnly end, bool monthly)
    {
        private readonly SortedDictionary<DateOnly, Bucket> days = [];
        private readonly List<ReadingRecord> sessions = [];
        private readonly HashSet<string> titles = [];
        private readonly HashSet<string> unknown = [];
        private int finished;
        private int untracked;
        private readonly Bucket total = new();
        private readonly ProfileAccumulator profile = new();

        public bool Contains(DateOnly date) => (start == null || date >= start) && date <= end;

        public void Initial(string id, int pages, double books, bool complete, int length, Guid? cycle = null)
        {
            if (start != null || (pages == 0 && !complete))
                return;
            total.Add(pages, 0, books);
            profile.Add(id, cycle, pages, 0, books, complete);
            untracked += pages;
            titles.Add(id);
            if (complete)
                finished++;
            else if (length <= 0)
                unknown.Add(id);
        }

        public void Add(string id, Guid? cycle, DateOnly date, double pages, long duration, double books, bool complete, int length)
        {
            if (!Contains(date))
                return;
            if (!days.TryGetValue(date, out Bucket? day))
                days[date] = day = new();
            day.Add(pages, duration, books);
            profile.Add(id, cycle, pages, duration, books, complete);
            total.Add(pages, duration, books);
            if (pages > 0 || complete)
                titles.Add(id);
            if (complete)
                finished++;
            else if (length <= 0 && pages > 0)
                unknown.Add(id);
        }

        public void Record(DateOnly date, string? title, int pages, long duration)
        {
            if (Contains(date))
                sessions.Add(new(date, title, pages, duration, duration > 0 ? pages * 3600000d / duration : null));
        }

        private static ReadingRecords Best(List<ReadingRecord> rows) => new(
            rows.Where(x => x.Pages > 0).MaxBy(x => x.Pages),
            rows.Where(x => x.Milliseconds > 0).MaxBy(x => x.Milliseconds),
            rows.Where(x => x.Milliseconds >= 600000 && x.Pages >= 5).MaxBy(x => x.Speed)
        );

        public StatisticsPeriod Result(
            DateOnly today, Dictionary<string, LibraryItem> books, HashSet<Guid> repeats, HabitAccumulator? habits = null
        )
        {
            DateOnly first = start ?? days.Keys.FirstOrDefault(end);
            int MonthsSinceFirst(DateOnly d) => (d.Year - first.Year) * 12 + d.Month - first.Month;
            bool useMonths = start == null && MonthsSinceFirst(end) < 36;
            int Index(DateOnly d) => useMonths ? MonthsSinceFirst(d)
                : start == null ? d.Year - first.Year : monthly ? d.Day - 1 : d.Month - 1;
            int count = Index(end) + 1;
            Bucket[] points = Enumerable.Range(0, count).Select(_ => new Bucket()).ToArray();
            List<ReadingRecord> records = [];
            foreach ((DateOnly date, Bucket day) in days)
            {
                Bucket point = points[Index(date)];
                point.Pages += day.Pages;
                point.TimedPages += day.TimedPages;
                point.Duration += day.Duration;
                point.Books += day.Books;
                records.Add(new(date, null, day.Pages, day.Duration, day.Speed));
            }
            double tracked = total.Pages - untracked;
            return new(total.Point, finished, titles.Count, untracked, unknown.Count, first.Year,
                useMonths ? first.Month : null,
                days.Count == 0 ? null : tracked / days.Count,
                days.Count == 0 ? null : tracked / (end.DayNumber - first.DayNumber + 1),
                points.Select(x => x.Point).ToArray(), Best(sessions), Best(records),
                habits?.Result(first, end, today, records, sessions), profile.Result(books, repeats));
        }
    }

    public static StatisticsResult Calculate(
        IEnumerable<Tuple<LibraryItem, HasInLibrary>> entries,
        List<ReadingCycle> cycles,
        List<ReadingSession> sessions,
        TimeZoneInfo zone,
        DateTimeOffset now,
        int? year,
        int? month,
        int comparison = 1
    )
    {
        DateOnly Local(long ms) => DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(ms), zone).DateTime
        );
        DateOnly today = Local(now.ToUnixTimeMilliseconds());
        DateOnly? start = year.HasValue ? new DateOnly(year.Value, month ?? 1, 1) : null;
        DateOnly Shift(DateOnly date, int n) => month.HasValue ? date.AddMonths(n) : date.AddYears(n);
        DateOnly end = start.HasValue ? Shift(start.Value, 1).AddDays(-1) : today;
        bool ongoing = end >= today;
        Period current = new(start, ongoing ? today : end, month.HasValue);
        Period? previous = start.HasValue
            ? new(Shift(start.Value, -comparison),
                ongoing ? Shift(today, -comparison) : Shift(start.Value, 1 - comparison).AddDays(-1), month.HasValue)
            : null;
        Period[] periods = previous == null ? [current] : [current, previous];
        HabitAccumulator habits = new(zone);

        var books = entries.ToDictionary(x => x.Item1.BookId, x => x.Item1);
        var byBook = cycles.ToLookup(x => x.BookId);
        var rows = sessions.Where(x => x.SessionEnd != null).ToLookup(x => (x.BookId, x.CycleId));
        HashSet<Guid> repeats = byBook.SelectMany(group => group
            .Where(c => c.InitialPage > 0
                || rows[(c.BookId, c.Id)].Any(r => !r.ExcludeFromStatistics && r.PagesRead > 0)
                || (c.Status == EReadingStatus.FINISHED && !rows.Contains((c.BookId, c.Id))))
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Started).Skip(1).Select(c => c.Id)).ToHashSet();
        foreach (var (book, edge) in entries)
        {
            if (byBook.Contains(book.BookId) || rows.Contains((book.BookId, null)) || edge.Status == EReadingStatus.UNREAD)
                continue;
            bool complete = edge.Status == EReadingStatus.FINISHED;
            int pages = complete && book.TotalPages > 0 ? book.TotalPages : edge.ReadPages;
            current.Initial(book.BookId, pages, complete ? 1 : Fraction(pages, book.TotalPages), complete, book.TotalPages);
        }

        var groups = cycles.ToDictionary(x => (x.BookId, (Guid?)x.Id), x => (ReadingCycle?)x);
        foreach (var group in rows)
            groups.TryAdd(group.Key, null);
        foreach (var ((id, cycleId), cycle) in groups)
        {
            books.TryGetValue(id, out LibraryItem? book);
            int length = book?.TotalPages ?? 0;
            ReadingSession[] history = rows[(id, cycleId)].OrderBy(x => x.SessionStart).ToArray();
            bool done = cycle?.Status == EReadingStatus.FINISHED;
            bool imported = done && history.Length == 0;
            int initial = imported && length > 0 ? length : cycle?.InitialPage ?? 0;
            double credited = imported ? 1 : Fraction(initial, length);
            current.Initial(id, initial, credited, imported, length, cycleId);
            foreach (ReadingSession row in history)
            {
                if (row.ExcludeFromStatistics || row.SessionEnd is not long stop || stop < row.SessionStart)
                    continue;
                int pages = Math.Max(0, row.PagesRead);
                long duration = stop - row.SessionStart;
                bool complete = done && row == history[^1];
                double share = complete && length <= 0 ? 1 : Math.Min(1 - credited, Fraction(pages, length));
                credited += share;
                foreach (Period period in periods)
                    period.Record(Local(row.SessionStart), book?.Title, pages, duration);

                long cursor = row.SessionStart;
                do
                {
                    DateOnly date = Local(cursor);
                    long next = stop;
                    if (date != Local(stop))
                    {
                        next = Math.Min(stop, Midnight(date.AddDays(1), zone));
                    }
                    double ratio = duration == 0 ? 1 : (next - cursor) / (double)duration;
                    if (current.Contains(date))
                        habits.Add(date, cursor, next, pages * ratio, cursor == row.SessionStart);
                    foreach (Period period in periods)
                        period.Add(id, cycleId, date, pages * ratio, next - cursor, share * ratio, complete && next == stop, length);
                    cursor = next;
                } while (cursor < stop);
            }
        }
        return new(current.Result(today, books, repeats, habits), previous?.Result(today, books, repeats));
    }

    private static double Fraction(int pages, int length) => length > 0 ? Math.Clamp((double)pages / length, 0, 1) : 0;
}
