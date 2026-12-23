using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Repositories.Base;

namespace ReadingJourneyApi.Repositories.MongoDB;

public sealed class CredentialRepository(MongoContext db, TimeProvider clock) : MongoRepository<Credential>(db, "credentials", clock), ICredentialRepository
{
    public Task<Credential?> ByUser(Guid userId, CancellationToken ct)
    {
        return One(x => x.UserId == userId, ct);
    }

    public Task<Credential?> ReplacePassword(Credential current, string hash, List<string> history, CancellationToken ct)
    {
        return Change(x => x.Id == current.Id && x.SecurityStamp == current.SecurityStamp, Builders<Credential>.Update.Set(x => x.SecurityStamp, Guid.CreateVersion7()).Set(x => x.PasswordHash, hash).Set(x => x.PasswordHistory, history).Set(x => x.PasswordChangedAt, Now), ct);
    }
}
