using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Interfaces.Repositories;

public interface IMfaConfigRepository : IMongoRepository<MfaConfig>
{
    Task<MfaConfig?> ByUser(Guid userId, CancellationToken ct);
    Task<MfaConfig?> Claim(Guid id, long step, CancellationToken ct);
}
