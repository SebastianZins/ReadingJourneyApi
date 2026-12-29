using ReadingJourneyApi.DTOs.V1.BookData;
using ReadingJourneyApi.Mappings;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.Memgraph.Relationships;
using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Services;

public sealed class ReadingWorkflow(
    MongoContext db,
    ILibraryRepository library,
    IReadingSessionRepository sessionRepository,
    IGraphExecutor graph,
    TimeProvider clock
)
{
    private readonly IMongoCollection<ReadingSession> sessions = db.Collection<ReadingSession>("readingSessions");
    private readonly IMongoCollection<ReadingCycle> cycles = db.Collection<ReadingCycle>("readingCycles");
    private static readonly SemaphoreSlim[] Gates = Enumerable.Range(0, 256)
        .Select(_ => new SemaphoreSlim(1))
        .ToArray();

    public static async Task SerializeAsync(Guid user, Func<Task> change, CancellationToken ct)
    {
        SemaphoreSlim gate = Gates[(byte)user.GetHashCode()];
        await gate.WaitAsync(ct);
        try
        {
            await change();
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<ReadingHomeDto> HomeAsync(Guid user, CancellationToken ct)
    {
        ReadingSession? session = await sessions
            .Find(x => x.UserId == user && x.SessionEnd == null)
            .FirstOrDefaultAsync(ct)
            ?? await sessions
                .Find(x => x.UserId == user)
                .SortByDescending(x => x.SessionStart)
                .FirstOrDefaultAsync(ct);
        if (session == null)
            return new(null, null, []);

        List<Tuple<LibraryItem, HasInLibrary>> entries = await library.GetLibraryItemsAsync(
            ct,
            user,
            orderBy: null,
            status: EReadingStatus.READING
        );
        Dictionary<string, long> activity = await sessionRepository.LastReadByBookAsync(user, ct);
        List<BookLibraryDataDto> books = entries
            .Where(x => !x.Item2.IsHidden && x.Item2.Status == EReadingStatus.READING)
            .Where(x => activity.ContainsKey(x.Item1.BookId))
            .OrderByDescending(x => x.Item1.BookId == session.BookId && session.SessionEnd == null)
            .ThenByDescending(x => activity[x.Item1.BookId])
            .ThenBy(x => x.Item1.BookId, StringComparer.Ordinal)
            .Take(3)
            .Select(x => x.Item1.ToDto(x.Item2))
            .ToList();

        BookLibraryDataDto? book = books.Find(x => x.Id == session.BookId);
        if (book == null)
        {
            // A hidden book still needs a stop button while its timer is running.
            Tuple<LibraryItem, HasInLibrary>? entry = entries.Find(x => x.Item1.BookId == session.BookId)
                ?? await library.GetLibraryItemAsync(session.BookId, user, ct);
            if (entry != null && (!entry.Item2.IsHidden || session.SessionEnd == null))
                book = entry.Item1.ToDto(entry.Item2);
        }
        if (book == null && books.Count > 0)
        {
            book = books[0];
            session = await sessions
                .Find(x => x.UserId == user && x.BookId == book.Id)
                .SortByDescending(x => x.SessionStart)
                .FirstOrDefaultAsync(ct);
        }
        return new(book == null ? null : session?.ToDto(), book, books);
    }

    public async Task<object> SummaryAsync(Guid user, string? bookId, CancellationToken ct)
    {
        ReadingSession? active = await sessions
            .Find(x => x.UserId == user && x.SessionEnd == null)
            .FirstOrDefaultAsync(ct);
        List<ReadingCycle> history = await cycles
            .Find(x => x.UserId == user && (bookId == null || x.BookId == bookId))
            .SortByDescending(x => x.CreatedAt)
            .ToListAsync(ct);
        foreach (IGrouping<string, ReadingCycle> group in history.GroupBy(x => x.BookId))
        {
            ReadingCycle current = group.First();
            current.AllTimeDuration = group.Sum(x => x.TotalReadingTime);
            ReadingCycle? last = group.MaxBy(x => x.LastRead);
            current.LastRead = last?.LastRead;
            current.LastDuration = last?.LastDuration ?? 0;
        }
        long count = bookId == null ? 0 : await sessions.CountDocumentsAsync(
            x => x.UserId == user && x.BookId == bookId, cancellationToken: ct
        );
        return new
        {
            active,
            cycles = bookId == null ? history.DistinctBy(x => x.BookId) : history.AsEnumerable(),
            count
        };
    }

    public Task ClearAsync(Guid user, string? book, CancellationToken ct) =>
        cycles.DeleteManyAsync(x => x.UserId == user && (book == null || x.BookId == book), ct);

    private static void Require(bool condition)
    {
        if (!condition)
            throw new ArgumentException("Ungültige Zeit, Seitenzahl oder Aktion.");
    }

    private static void ApplyPages(ReadingCycle cycle, ReadingSession row, int total)
    {
        if (row.SessionEnd is not long end)
            return;
        long next = (long)row.SessionStartPage + row.PagesRead;
        Require(next >= 0 && next <= (total > 0 ? total : int.MaxValue));
        cycle.ReadPages = (int)next;
        row.SessionEndPage = cycle.ReadPages;
        cycle.LastRead = end;
        cycle.LastDuration = end - row.SessionStart;
        if (!row.ExcludeFromStatistics)
            UpdateStatistics(cycle, row, 1);
    }

    private static void UpdateStatistics(ReadingCycle cycle, ReadingSession row, int direction)
    {
        cycle.PositivePages += direction * (long)Math.Max(0, row.PagesRead);
        cycle.SessionCount += direction;
        cycle.TotalReadingTime += direction * (row.SessionEnd!.Value - row.SessionStart);
    }

    public async Task ChangeAsync(Guid user, ReadingAction command, CancellationToken ct)
    {
        string book = command.BookId;
        string action = command.Action;
        Require(!string.IsNullOrWhiteSpace(book));
        var entry = await library.GetLibraryItemAsync(book, user, ct) ?? throw new KeyNotFoundException();
        HasInLibrary edge = entry.Item2;
        long now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        ReadingSession? active = await sessions
            .Find(x => x.UserId == user && x.SessionEnd == null)
            .FirstOrDefaultAsync(ct);
        ReadingSession? row = null;
        if (action is "edit" or "stop" or "delete")
        {
            row = await sessions
                .Find(x => x.UserId == user && x.BookId == book && x.Id == command.SessionId)
                .FirstOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
            if (row.UpdatedAt != command.Version)
                throw new ReadingConflict();
        }
        ReadingCycle? latest = await cycles
            .Find(x => x.UserId == user && x.BookId == book)
            .SortByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);
        ReadingCycle? previous = latest;
        if (row?.CycleId is Guid cycleId && cycleId != latest?.Id)
            previous = await cycles.Find(x => x.UserId == user && x.Id == cycleId).FirstAsync(ct);

        Require(!command.NewCycle || (action == "start" && (previous?.Status ?? edge.Status) is EReadingStatus.CANCELED or EReadingStatus.FINISHED));
        bool reset = command.NewCycle || (action == "start" && (previous?.Status ?? edge.Status) == EReadingStatus.FINISHED);
        int initial = reset ? 0 : edge.ReadPages;
        long duration = reset ? 0 : edge.TotalReadingTime ?? 0;
        ReadingCycle cycle = (!reset ? previous : null) ?? new ReadingCycle
        {
            UserId = user,
            BookId = book,
            CreatedAt = Math.Max(now, (latest?.CreatedAt ?? 0) + 1),
            InitialPage = initial,
            ReadPages = initial,
            InitialDuration = duration,
            TotalReadingTime = duration,
            Started = reset ? now : edge.Started ?? now,
            Status = reset ? EReadingStatus.READING : edge.Status
        };
        bool current = latest == previous || reset;
        int total = entry.Item1.TotalPages;
        switch (action)
        {
            case "initial":
                Require(previous == null && edge.Status != EReadingStatus.FINISHED && active?.BookId != book);
                Require(command.Pages >= 0 && (total <= 0 || command.Pages <= total));
                Require(!await sessions.Find(x => x.UserId == user && x.BookId == book).AnyAsync(ct));
                cycle.InitialPage = cycle.ReadPages = command.Pages!.Value;
                cycle.Status = EReadingStatus.READING;
                break;
            case "position":
                if (active?.BookId == book)
                    throw new ReadingConflict();
                Require(command.Pages >= 0 && (total <= 0 || command.Pages <= total));
                Require(cycle.Status != EReadingStatus.FINISHED);
                cycle.ReadPages = command.Pages!.Value;
                cycle.Positions.Add(new(now, cycle.ReadPages));
                cycle.Status = EReadingStatus.READING;
                cycle.Finished = null;
                break;
            case "start":
                if (active != null)
                    throw new ReadingConflict();
                // Preserve an imported reading before replacing the library edge on reread.
                if (reset && latest == null)
                {
                    await cycles.InsertOneAsync(new ReadingCycle
                    {
                        UserId = user,
                        BookId = book,
                        CreatedAt = now - 1,
                        Status = edge.Status,
                        InitialPage = edge.ReadPages,
                        ReadPages = edge.ReadPages,
                        Started = edge.Started ?? now,
                        Finished = edge.Finished,
                        InitialDuration = edge.TotalReadingTime ?? 0,
                        TotalReadingTime = edge.TotalReadingTime ?? 0
                    }, cancellationToken: ct);
                }
                cycle.Status = EReadingStatus.READING;
                cycle.Finished = null;
                await sessions.InsertOneAsync(new ReadingSession
                {
                    UserId = user,
                    BookId = book,
                    CycleId = cycle.Id,
                    SessionStart = now,
                    SessionStartPage = cycle.ReadPages,
                    ExcludeFromStatistics = command.ExcludeFromStatistics ?? false
                }, cancellationToken: ct);
                break;
            case "status":
                Require(active?.BookId != book && command.Status is EReadingStatus.READING
                    or EReadingStatus.PAUSED or EReadingStatus.CANCELED or EReadingStatus.FINISHED);
                cycle.Status = command.Status!.Value;
                cycle.Finished = cycle.Status == EReadingStatus.FINISHED ? now : null;
                break;
            case "stop":
                bool finished = command.Status == EReadingStatus.FINISHED;
                Require(row!.SessionEnd == null && now >= row.SessionStart);
                Require(command.Pages.HasValue || (finished && total > 0));
                row.SessionEnd = now;
                row.ExcludeFromStatistics = command.ExcludeFromStatistics ?? row.ExcludeFromStatistics;
                if (row.CycleId == null)
                    row.SessionStartPage = cycle.ReadPages;
                row.PagesRead = command.Pages ?? total - row.SessionStartPage;
                row.CycleId = cycle.Id;
                row.UpdatedAt = Math.Max(now, row.UpdatedAt + 1);
                ApplyPages(cycle, row, total);
                cycle.Status = finished ? EReadingStatus.FINISHED : EReadingStatus.READING;
                cycle.Finished = finished ? now : null;
                ReplaceOneResult saved = await sessions.ReplaceOneAsync(
                    x => x.UserId == user && x.Id == row.Id && x.UpdatedAt == command.Version,
                    row, cancellationToken: ct
                );
                if (saved.MatchedCount != 1)
                    throw new ReadingConflict();
                break;
            case "delete" when row!.SessionEnd == null:
                await sessions.DeleteOneAsync(x => x.Id == row.Id && x.UserId == user && x.SessionEnd == null, ct);
                return;
            case "edit" when row!.SessionEnd != null && command.Start == row.SessionStart
                && command.End == row.SessionEnd && command.Pages == row.PagesRead
                && command.ExcludeFromStatistics is bool excluded && row.CycleId != null:
                // Changing visibility alone does not require replaying the session history.
                if (excluded == row.ExcludeFromStatistics)
                    return;
                UpdateStatistics(cycle, row, excluded ? -1 : 1);
                UpdateResult updated = await sessions.UpdateOneAsync(
                    x => x.UserId == user && x.Id == row.Id && x.UpdatedAt == command.Version,
                    Builders<ReadingSession>.Update
                        .Set(x => x.ExcludeFromStatistics, excluded)
                        .Set(x => x.UpdatedAt, Math.Max(now, row.UpdatedAt + 1)),
                    cancellationToken: ct
                );
                if (updated.MatchedCount != 1)
                    throw new ReadingConflict();
                break;
            case "manual":
            case "edit":
            case "delete":
                Require(action == "manual" || row!.SessionEnd != null);
                await RebuildAsync(cycle, command, row, total, now, ct);
                if (cycle.Status == EReadingStatus.UNREAD)
                    cycle.Status = EReadingStatus.READING;
                break;
            default:
                throw new ArgumentException();
        }
        cycle.UpdatedAt = now;
        await cycles.ReplaceOneAsync(x => x.Id == cycle.Id, cycle, new ReplaceOptions { IsUpsert = true }, ct);
        if (current)
            await MirrorAsync(cycle, ct);
    }

    // Only historical changes require replay. Validate every resulting page before writing.
    private async Task RebuildAsync(
        ReadingCycle cycle, ReadingAction command, ReadingSession? row, int total, long now, CancellationToken ct
    )
    {
        Guid user = cycle.UserId;
        List<ReadingSession> rows = await sessions
            .Find(x => x.UserId == user && x.CycleId == cycle.Id)
            .ToListAsync(ct);
        rows.RemoveAll(x => x.Id == row?.Id);
        List<WriteModel<ReadingSession>> writes = [];
        if (command.Action == "delete")
        {
            writes.Add(new DeleteOneModel<ReadingSession>(
                Builders<ReadingSession>.Filter.Where(x => x.Id == row!.Id && x.UserId == user)
            ));
        }
        else
        {
            Require(command.Pages.HasValue && command.Start >= 0 && command.End <= now && command.Start < command.End);
            row ??= new ReadingSession { BookId = cycle.BookId, UserId = user };
            row.CycleId = cycle.Id;
            row.SessionStart = command.Start!.Value;
            row.SessionEnd = command.End;
            row.PagesRead = command.Pages!.Value;
            row.ExcludeFromStatistics = command.ExcludeFromStatistics ?? row.ExcludeFromStatistics;
            bool overlaps = await sessions
                .Find(x => x.UserId == user && x.Id != row.Id && x.SessionStart < row.SessionEnd
                    && (x.SessionEnd == null || x.SessionEnd > row.SessionStart))
                .AnyAsync(ct);
            Require(!overlaps);
            rows.Add(row);
        }
        cycle.ReadPages = cycle.InitialPage;
        cycle.TotalReadingTime = cycle.InitialDuration;
        cycle.LastDuration = cycle.PositivePages = cycle.SessionCount = 0;
        cycle.LastRead = null;
        // A position separates sessions already recorded from subsequent sessions.
        // Backdating the latter must not move them before the position. Keep older
        // sessions intact even when a new row is inserted earlier in the history.
        ReadingSession[] ordered = rows.OrderBy(x => x.SessionStart).ThenBy(x => x.CreatedAt).ToArray();
        long[] earliestCreation = new long[ordered.Length];
        long earliest = long.MaxValue;
        for (int i = ordered.Length - 1; i >= 0; i--)
        {
            earliest = Math.Min(earliest, ordered[i].CreatedAt);
            earliestCreation[i] = earliest;
        }

        Queue<PagePosition> positions = new(cycle.Positions.OrderBy(x => x.At));
        for (int i = 0; i < ordered.Length; i++)
        {
            ReadingSession session = ordered[i];
            while (positions.TryPeek(out PagePosition? position) && position.At <= earliestCreation[i])
                cycle.ReadPages = positions.Dequeue().Page;
            int before = session.SessionStartPage;
            int? endBefore = session.SessionEndPage;
            session.SessionStartPage = cycle.ReadPages;
            ApplyPages(cycle, session, total);
            if (before == session.SessionStartPage && endBefore == session.SessionEndPage && session != row)
                continue;
            session.UpdatedAt = Math.Max(now, session.UpdatedAt + 1);
            writes.Add(new ReplaceOneModel<ReadingSession>(
                Builders<ReadingSession>.Filter.Where(x => x.Id == session.Id && x.UserId == user), session
            ) { IsUpsert = session == row && command.Action == "manual" });
        }
        if (positions.Count > 0)
            cycle.ReadPages = positions.Last().Page;
        if (rows.Count > 0 || cycle.Positions.Count > 0)
            cycle.Started = rows.Select(x => x.SessionStart).Concat(cycle.Positions.Select(x => x.At)).Min();
        await sessions.BulkWriteAsync(writes, cancellationToken: ct);
    }

    private Task MirrorAsync(ReadingCycle cycle, CancellationToken ct) =>
        new GraphClient(graph)
            .Cypher.Match("(u:User)-[rel:HAS_IN_LIBRARY]->(item:LibraryItem)")
            .Where("u.id = $userId AND item.bookId = $bookId")
            .Set("rel.currentReadingCycleId = $cycleId, rel.readPages = $pages, rel.status = $status")
            .Set("rel.totalReadingTime = $duration, rel.started = $started, rel.finished = $finished, rel.updatedAt = $now")
            .WithParams(new
            {
                userId = cycle.UserId,
                bookId = cycle.BookId,
                cycleId = cycle.Id,
                pages = cycle.ReadPages,
                status = cycle.Status.ToString(),
                duration = cycle.TotalReadingTime,
                started = cycle.Started,
                finished = cycle.Finished,
                now = cycle.UpdatedAt
            })
            .ExecuteWithoutResultsAsync(ct);
}

public sealed class ReadingConflict : Exception;
