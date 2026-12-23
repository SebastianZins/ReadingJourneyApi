using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Repositories.Base;

namespace ReadingJourneyApi.Repositories.MongoDB;

public sealed class MfaConfigRepository(MongoContext db, TimeProvider clock)
    : MongoRepository<MfaConfig>(db, "mfaConfigs", clock),
        IMfaConfigRepository
{
    /// <summary>Finds the MFA configuration for a user.</summary>
    public async Task<MfaConfig?> ByUser(Guid userId, CancellationToken ct)
    {
        return await One(x => x.UserId == userId, ct);
    }

    /// <summary>Records a newer MFA step if it has not been used.</summary>
    public async Task<MfaConfig?> Claim(Guid id, long step, CancellationToken ct)
    {
        return await Change(
            x => x.Id == id && x.LastStep < step,
            Builders<MfaConfig>.Update.Set(x => x.LastStep, step),
            ct
        );
    }
}
