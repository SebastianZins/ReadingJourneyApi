using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Interfaces.Repositories;

/// <summary>Provides MongoDB CRUD for a user's reading sessions.</summary>
public interface IReadingSessionRepository : IMongoRepository<ReadingSession> { }
