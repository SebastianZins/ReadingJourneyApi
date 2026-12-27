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
        /// <inheritdoc/>
        public async Task<Dictionary<string, long>> LastReadByBookAsync(
            Guid userId,
            CancellationToken ct
        )
        {
            var times = await Data
                .Aggregate()
                .Match(session => session.UserId == userId)
                .Group(
                    session => session.BookId,
                    group => new
                    {
                        BookId = group.Key,
                        LastRead = group.Max(session => session.SessionEnd ?? session.SessionStart),
                    }
                )
                .ToListAsync(ct);
            return times.ToDictionary(entry => entry.BookId, entry => entry.LastRead);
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
            bool onlyRunning,
            bool onlyPaused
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

            if (onlyRunning || onlyPaused)
            {
                filters.Add(filterBuilder.Eq(x => x.SessionEnd, null));
                if (onlyPaused)
                {
                    filters.Add(filterBuilder.Eq(x => x.IsPaused, true));
                }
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
                .Set(x => x.IsPaused, session.IsPaused)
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
