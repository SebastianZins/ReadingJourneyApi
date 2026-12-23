using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Repositories.Base;

namespace ReadingJourneyApi.Repositories.MongoDB;

public sealed class MfaConfigRepository(MongoContext db, TimeProvider clock) : MongoRepository<MfaConfig>(db, "mfaConfigs", clock), IMfaConfigRepository
{
    public Task<MfaConfig?> ByUser(Guid userId, CancellationToken ct)
    {
        return One(x => x.UserId == userId, ct);
    }

    public Task<MfaConfig?> Claim(Guid id, long step, CancellationToken ct)
    {
        return Change(x => x.Id == id && x.LastStep < step, Builders<MfaConfig>.Update.Set(x => x.LastStep, step), ct);
    }
}
