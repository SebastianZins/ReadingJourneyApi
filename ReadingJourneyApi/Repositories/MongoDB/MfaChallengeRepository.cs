using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Repositories.Base;

namespace ReadingJourneyApi.Repositories.MongoDB;

public sealed class MfaChallengeRepository(MongoContext db, TimeProvider clock) : MongoRepository<MfaChallenge>(db, "mfaChallenges", clock), IMfaChallengeRepository
{
    /// <summary>Increments the attempt count for an eligible MFA challenge.</summary>
    public async Task<MfaChallenge?> Attempt(string hash, int max, CancellationToken ct)
    {
        return await Change(x => x.TokenHash == hash && x.ExpiresAt > Now && x.Attempts < max, Builders<MfaChallenge>.Update.Inc(x => x.Attempts, 1), ct);
    }

    /// <summary>Removes and returns the matching unexpired challenge.</summary>
    public async Task<MfaChallenge?> Consume(string hash, CancellationToken ct)
    {
        return await Take(x => x.TokenHash == hash && x.ExpiresAt > Now, ct);
    }

    /// <summary>Deletes challenges issued for the given user and security stamp.</summary>
    public async Task<long> Revoke(Guid userId, Guid stamp, CancellationToken ct)
    {
        return await DeleteMany(x => x.UserId == userId && x.SecurityStamp == stamp, ct);
    }
}
