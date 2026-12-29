using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Repositories.Base;

namespace ReadingJourneyApi.Repositories.MongoDB
{
    public class ReadingSessionRepository(MongoContext db, TimeProvider clock)
        : MongoRepository<ReadingSession>(db, "readingSessions", clock),
            IReadingSessionRepository
    {
        private readonly IMongoCollection<ReadingCycle> cycles = db.Collection<ReadingCycle>("readingCycles");

        /// <inheritdoc/>
        public async Task<Dictionary<string, long>> LastReadByBookAsync(
            Guid userId,
            CancellationToken ct
        )
        {
            // Use one row per cycle. Only open and pre-cycle sessions need the raw history.
            var completed = await cycles
                .Aggregate()
                .Match(cycle => cycle.UserId == userId && cycle.LastRead != null)
                .Group(
                    cycle => cycle.BookId,
                    group => new { BookId = group.Key, LastRead = group.Max(cycle => cycle.LastRead) }
                )
                .ToListAsync(ct);
            var times = await Data
                .Aggregate()
                .Match(session => session.UserId == userId && (session.CycleId == null || session.SessionEnd == null))
                .Group(
                    session => session.BookId,
                    group => new
                    {
                        BookId = group.Key,
                        LastRead = group.Max(session => session.SessionEnd ?? session.SessionStart),
                    }
                )
                .ToListAsync(ct);
            Dictionary<string, long> result = times.ToDictionary(entry => entry.BookId, entry => entry.LastRead);
            foreach (var time in completed)
                result[time.BookId] = Math.Max(result.GetValueOrDefault(time.BookId), time.LastRead!.Value);
            return result;
        }

        /// <inheritdoc/>
        public async Task<List<ReadingSession>> GetSessionsAsync(
            CancellationToken ct,
            Guid userId,
            string? bookId,
            string orderBy,
            bool orderAscending,
            int skip,
            int limit,
            bool onlyRunning
        )
        {
            FilterDefinitionBuilder<ReadingSession> filterBuilder =
                new FilterDefinitionBuilder<ReadingSession>();

            List<FilterDefinition<ReadingSession>> filters = new List<
                FilterDefinition<ReadingSession>
            >()
            {
                filterBuilder.Eq(x => x.UserId, userId),
            };

            if (bookId != null)
            {
                filters.Add(filterBuilder.Eq(x => x.BookId, bookId));
            }

            if (onlyRunning)
            {
                filters.Add(filterBuilder.Eq(x => x.SessionEnd, null));
            }

            List<ReadingSession> sessions = await PageSorted(
                filterBuilder.And(filters),
                skip,
                limit,
                orderBy,
                orderAscending,
                ct
            );
            return sessions;
        }

        /// <inheritdoc/>
        public async Task<ReadingSession?> GetSessionAsync(
            CancellationToken ct,
            Guid userId,
            Guid sessionId
        )
        {
            FilterDefinitionBuilder<ReadingSession> filterBuilder =
                new FilterDefinitionBuilder<ReadingSession>();

            FilterDefinition<ReadingSession> filter = filterBuilder.And(
                filterBuilder.Eq(x => x.UserId, userId),
                filterBuilder.Eq(x => x.Id, sessionId)
            );

            ReadingSession? session = await One(filter, ct);
            return session;
        }

        /// <inheritdoc/>
        public async Task DeleteSessionAsync(CancellationToken ct, Guid userId, Guid sessionId)
        {
            FilterDefinitionBuilder<ReadingSession> filterBuilder =
                new FilterDefinitionBuilder<ReadingSession>();

            FilterDefinition<ReadingSession> filter = filterBuilder.And(
                filterBuilder.Eq(x => x.UserId, userId),
                filterBuilder.Eq(x => x.Id, sessionId)
            );

            await DeleteAsync(filter, ct);
        }

        /// <inheritdoc/>
        public async Task DeleteAllBookSessionsAsync(
            CancellationToken ct,
            Guid userId,
            string bookId
        )
        {
            FilterDefinitionBuilder<ReadingSession> filterBuilder =
                new FilterDefinitionBuilder<ReadingSession>();

            FilterDefinition<ReadingSession> filter = filterBuilder.And(
                filterBuilder.Eq(x => x.UserId, userId),
                filterBuilder.Eq(x => x.BookId, bookId)
            );

            await DeleteMany(filter, ct);
        }

        /// <inheritdoc/>
        public async Task DeleteAllUserSessionsAsync(CancellationToken ct, Guid userId)
        {
            await DeleteMany(
                new FilterDefinitionBuilder<ReadingSession>().Eq(x => x.UserId, userId),
                ct
            );
        }

        /// <inheritdoc/>
        public async Task<bool> UpdateSessionAsync(
            CancellationToken ct,
            Guid userId,
            ReadingSession session
        )
        {
            long original = session.UpdatedAt;
            UpdateDefinition<ReadingSession> update = Builders<ReadingSession>
                .Update.Set(x => x.SessionStart, session.SessionStart)
                .Set(x => x.SessionStartPage, session.SessionStartPage)
                .Set(x => x.SessionEnd, session.SessionEnd)
                .Set(x => x.SessionEndPage, session.SessionEndPage)
                .Set(x => x.PagesRead, session.PagesRead)
                .Set(x => x.ExcludeFromStatistics, session.ExcludeFromStatistics)
                .Set(x => x.UpdatedAt, Math.Max(Now, original + 1));

            UpdateResult result = await Data.UpdateOneAsync(
                x => x.UserId == userId && x.Id == session.Id && x.UpdatedAt == original,
                update,
                cancellationToken: ct
            );
            return result.MatchedCount == 1;
        }
    }
}
