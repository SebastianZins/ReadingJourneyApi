using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Repositories.Base;

namespace ReadingJourneyApi.Repositories.MongoDB
{
    public class ReadingSessionRepository(MongoContext db, TimeProvider clock)
        : MongoRepository<ReadingSession>(db, "readingSessions", clock),
            IReadingSessionRepository
    {
        public async Task<List<ReadingSession>> GetSessionsAsync(
            CancellationToken ct,
            Guid userId,
            Guid bookId,
            string orderBy = "sessionStart",
            bool orderAscending = false,
            int skip = 0,
            int limit = 0,
            bool onlyRunning = false,
            bool onlyPaused = false
        )
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            FilterDefinitionBuilder<ReadingSession> filterBuilder =
                new FilterDefinitionBuilder<ReadingSession>();

            List<FilterDefinition<ReadingSession>> filters = new List<
                FilterDefinition<ReadingSession>
            >()
            {
                filterBuilder.Eq(x => x.UserId, userId),
                filterBuilder.Eq(x => x.BookId, bookId),
            };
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

        public async Task<ReadingSession?> GetSessionAsync(
            CancellationToken ct,
            Guid userId,
            Guid sessionId
        )
        {
            ReadingSession? session = await One(x => x.UserId == userId && x.Id == sessionId, ct);
            return session;
        }

        public async Task<ReadingSession?> GetRunnningSession(
            CancellationToken ct,
            Guid userId,
            Guid sessionId
        )
        {
            ReadingSession? session = await One(x => x.UserId == userId && x.Id == sessionId, ct);
            return session;
        }
    }
}
