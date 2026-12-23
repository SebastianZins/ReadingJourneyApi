using ReadingJourneyApi.Interfaces.Repositories;

namespace ReadingJourneyApi.Services
{
    public class ReadingSessionService(
        IReadingSessionRepository readingSessionsRepo,
        ILogger<ReadingSessionService> logger
    ) { }
}
