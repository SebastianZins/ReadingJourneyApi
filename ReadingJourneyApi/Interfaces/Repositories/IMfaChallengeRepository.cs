using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Interfaces.Repositories;

public interface IMfaChallengeRepository : IMongoRepository<MfaChallenge>
{
    Task<MfaChallenge?> Attempt(string hash, int max, CancellationToken ct);
    Task<MfaChallenge?> Consume(string hash, CancellationToken ct);
    Task<long> Revoke(Guid userId, Guid stamp, CancellationToken ct);
}
