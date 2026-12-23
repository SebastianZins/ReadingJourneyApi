using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Repositories.Base;

namespace ReadingJourneyApi.Repositories.MongoDB;

public sealed class SessionRepository(MongoContext db, TimeProvider clock) : MongoRepository<Session>(db, "sessions", clock), ISessionRepository
{
    public Task<Session?> ForRefresh(string hash, CancellationToken ct)
    {
        return One(x => x.RefreshHash == hash && x.ExpiresAt > Now && x.Limit > Now, ct);
    }

    public Task<Session?> Rotate(string hash, string replacement, long end, CancellationToken ct)
    {
        return Change(x => x.RefreshHash == hash && x.ExpiresAt > Now && x.Limit >= end, Builders<Session>.Update.Set(x => x.RefreshHash, replacement).Set(x => x.ExpiresAt, end).Set(x => x.PurgeAt, Timestamp.Utc(end)), ct);
    }

    public Task<long> Revoke(Guid userId, Guid stamp, CancellationToken ct)
    {
        return DeleteMany(x => x.UserId == userId && x.SecurityStamp == stamp, ct);
    }

    public Task<long> Logout(string? hash, Guid? sid, CancellationToken ct)
    {
        return DeleteMany(x => x.RefreshHash == hash || x.Id == sid, ct);
    }
}
