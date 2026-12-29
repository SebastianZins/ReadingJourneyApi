using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Models.Memgraph.Relationships;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Services;
using Xunit;

namespace ReadingJourneyApi.Tests;

public class ReadingStatisticsTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly Tuple<LibraryItem, HasInLibrary> Book = new(
        new() { BookId = "A", TotalPages = 100, Title = "Test" }, new()
    );

    private static ReadingSession Session(ReadingCycle cycle, string date, int minutes, int pages) =>
        new()
        {
            CycleId = cycle.Id,
            BookId = "A",
            SessionStart = DateTimeOffset.Parse(date).ToUnixTimeMilliseconds(),
            SessionEnd = DateTimeOffset.Parse(date).AddMinutes(minutes).ToUnixTimeMilliseconds(),
            PagesRead = pages
        };

    [Fact]
    public void GenresShareEachTitleAndAuthorNamesAreDeduplicated()
    {
        var book = Tuple.Create(new LibraryItem
        {
            BookId = "A", TotalPages = 200, Authors = ["Ada", " ada ", "Ben"],
            Categories = ["Fantasy / Urban", "Fantasy > Epic", "Fantasy / Urban", "Drama"]
        }, new HasInLibrary());
        ReadingCycle first = new() { BookId = "A", CreatedAt = 1, Status = EReadingStatus.FINISHED };
        ReadingCycle repeat = new() { BookId = "A", CreatedAt = 2 };
        var session = Session(repeat, "2026-01-05T09:00Z", 60, 100);
        var all = ReadingStatistics.Calculate([book], [repeat, first], [session], Berlin, Now, null, null);
        var profile = all.Current.Profile;
        Assert.Equal(1, profile.FirstReads);
        Assert.Equal(1, profile.Rereads);
        Assert.Equal(200, profile.MeanLength);
        Assert.Equal(2, profile.Authors.Length);
        Assert.Equal(1, profile.Genres.Sum(x => x.Total.Titles));
        Assert.Equal(1.5, profile.Genres.Sum(x => x.Total.Books));
        Assert.Equal(3600000, profile.Genres.Sum(x => x.Total.Milliseconds));
        Assert.Equal(75, profile.Genres.Single(x => x.Total.Name == "Fantasy").Children.First().Pages);
        var month = ReadingStatistics.Calculate([book], [repeat, first], [session], Berlin, Now, 2026, 1);
        Assert.Equal(0, month.Current.Profile.FirstReads);
        Assert.Equal(1, month.Current.Profile.Rereads);
        Assert.Equal(100, month.Current.Profile.Lengths.Single().Pages);
    }

    [Fact]
    public void ComparisonCanTargetSameMonthLastYearAndEndsAtSameDay()
    {
        ReadingCycle cycle = new() { BookId = "A" };
        var a = Session(cycle, "2025-01-10T09:00Z", 60, 30);
        var b = Session(cycle, "2025-01-11T09:00Z", 60, 50);
        var result = ReadingStatistics.Calculate([Book], [cycle], [a, b], Berlin, Now, 2026, 1, 12);
        Assert.Equal(30, result.Previous!.Total.Pages);
        Assert.Equal(30, result.Previous.Profile.Genres.Single().Total.Pages);
        Assert.Empty(result.Current.Profile.Genres);
    }

    [Fact]
    public void LocalMidnightSplitsVolumesButNotSessionRecords()
    {
        ReadingCycle cycle = new() { BookId = "A", Status = EReadingStatus.FINISHED };
        var session = Session(cycle, "2025-12-31T22:45Z", 60, 100);
        var stats = ReadingStatistics.Calculate([Book], [cycle], [session], Berlin, Now, 2026, 1);
        Assert.Equal(new StatisticsPoint(75, 2700000, .75, 100), stats.Current.Total);
        Assert.Equal(1, stats.Current.Finished);
        Assert.Null(stats.Current.Sessions.Pages);
        Assert.Equal(75, stats.Current.Days.Pages!.Pages);
        var habits = stats.Current.Habits!;
        Assert.Equal(0, habits.Summary.Count);
        Assert.Equal(new Activity(0, 75, 2700000), Assert.Single(habits.Calendar).Activity);
        Assert.Equal(new HourActivity(3, 0, new(0, 75, 2700000)), Assert.Single(habits.Hours));
        Assert.Equal(10, stats.Previous!.Points.Length);
        Assert.Equal(0, stats.Previous.Total.Pages);
        var past = ReadingStatistics.Calculate([Book], [cycle], [session], Berlin, Now, 2025, null);
        Assert.Equal(25, past.Current.Total.Pages);
        Assert.Equal(100, past.Current.Sessions.Pages!.Pages);
        Assert.Equal(0, past.Current.Finished);
    }

    [Fact]
    public void ExcludedFinishNeverBecomesAnImportedBook()
    {
        ReadingCycle cycle = new() { BookId = "A", Status = EReadingStatus.FINISHED, ReadPages = 100 };
        var session = Session(cycle, "2026-01-02T10:00Z", 60, 100);
        session.ExcludeFromStatistics = true;
        var stats = ReadingStatistics.Calculate([Book], [cycle], [session], Berlin, Now, null, null);
        Assert.Equal(new StatisticsPoint(0, 0, 0, null), stats.Current.Total);
        Assert.Equal(0, stats.Current.Finished);
    }

    [Fact]
    public void RereadsAreCappedIndividuallyAndTempoUsesWeightedTime()
    {
        ReadingCycle cycle = new() { BookId = "A", InitialPage = 50 };
        ReadingCycle first = new() { BookId = "A", Status = EReadingStatus.FINISHED };
        var a = Session(cycle, "2026-01-02T10:00Z", 5, 10);
        var b = Session(cycle, "2026-01-03T10:00Z", 120, 60);
        var stats = ReadingStatistics.Calculate([Book], [first, cycle], [a, b], Berlin, Now, null, null);
        Assert.Equal(new StatisticsPoint(220, 7500000, 2, 33.6), stats.Current.Total);
        Assert.Equal(1, stats.Current.Titles);
        Assert.Equal(30, stats.Current.Sessions.Speed!.Speed);
        Assert.Equal(35, stats.Current.PerReadingDay);
        Assert.Equal(70d / 9, stats.Current.PerCalendarDay);
        Assert.Equal(1, stats.Current.FirstMonth);
    }

    [Fact]
    public void ImportedBooksAndUnknownLengthsNeverInventTimedPages()
    {
        Tuple<LibraryItem, HasInLibrary> paused = new(
            new() { BookId = "B", TotalPages = 200 },
            new() { Status = EReadingStatus.PAUSED, ReadPages = 50 }
        );
        Tuple<LibraryItem, HasInLibrary> finished = new(
            new() { BookId = "C" }, new() { Status = EReadingStatus.FINISHED }
        );
        var stats = ReadingStatistics.Calculate([paused, finished], [], [], Berlin, Now, null, null);
        Assert.Equal(new StatisticsPoint(50, 0, 1.25, null), stats.Current.Total);
        Assert.Null(stats.Current.PerCalendarDay);
        Assert.Equal(1, stats.Current.Finished);
        Assert.Equal(0, stats.Current.Points.Single().Books);
    }

    [Fact]
    public void SpringClockChangeAndYearBoundaryUseLocalCalendarDays()
    {
        ReadingCycle cycle = new() { BookId = "A" };
        var session = Session(cycle, "2025-03-29T22:00Z", 1440, 96);
        var stats = ReadingStatistics.Calculate([Book], [cycle], [session], Berlin, Now, 2025, 3);
        Assert.Equal(4, stats.Current.Points[28].Pages);
        Assert.Equal(92, stats.Current.Points[29].Pages);
        Assert.Equal(0, stats.Current.Points[30].Pages);
        Assert.Equal(28, stats.Previous!.Points.Length);
        Assert.DoesNotContain(stats.Current.Habits!.Hours, h => h.Weekday == 6 && h.Hour == 2);
        Assert.Equal(86400000, stats.Current.Habits.Hours.Sum(h => h.Activity.Milliseconds));
    }

    [Fact]
    public void HabitsSplitHoursCountStartsOnceAndMeasureOnlyIncludedSessions()
    {
        ReadingCycle cycle = new() { BookId = "A" };
        var a = Session(cycle, "2026-01-05T09:50Z", 80, 80);
        var b = Session(cycle, "2026-01-06T09:00Z", 10, 20);
        var c = Session(cycle, "2026-01-09T09:00Z", 90, 60);
        var d = Session(cycle, "2026-01-09T12:00Z", 5, 10);
        var excluded = Session(cycle, "2026-01-07T09:00Z", 12, 9);
        excluded.ExcludeFromStatistics = true;
        var stats = ReadingStatistics.Calculate([Book], [cycle], [a, b, c, d, excluded], Berlin, Now, 2026, 1);
        var habits = stats.Current.Habits!;
        Assert.Equal(3, habits.Calendar.Length);
        Assert.Equal(2, habits.Longest);
        Assert.Equal(1, habits.Streak);
        Assert.Equal(4, habits.Summary.Count);
        Assert.Equal(45 * 60000, habits.Summary.MedianTime);
        Assert.Equal(40, habits.Summary.MedianPages);
        Assert.Equal(42.5, habits.Summary.MeanPages);
        Assert.Equal([1, 1, 0, 0, 0, 1, 1], habits.Summary.Histogram);
        Assert.Equal(4, habits.Hours.Sum(x => x.Activity.Sessions));
        Assert.Equal(new Activity(0, 60, 3600000), habits.Hours.Single(x => x.Weekday == 0 && x.Hour == 11).Activity);
        Assert.Null(stats.Previous!.Habits);
    }
}
