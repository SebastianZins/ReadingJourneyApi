using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Repositories.Base;

namespace ReadingJourneyApi.Repositories.MongoDB;

public sealed class SessionRepository(MongoContext db, TimeProvider clock)
    : MongoRepository<Session>(db, "sessions", clock),
        ISessionRepository
{
    /// <summary>Finds a session eligible for refresh.</summary>
    public async Task<Session?> ForRefresh(string hash, CancellationToken ct)
    {
        return await One(x => x.RefreshHash == hash && x.ExpiresAt > Now && x.Limit > Now, ct);
    }

    /// <summary>Replaces a refresh identifier and updates the expiry.</summary>
    public async Task<Session?> Rotate(string hash, string replacement, long end, CancellationToken ct)
    {
        return await Change(
            x => x.RefreshHash == hash && x.ExpiresAt > Now && x.Limit >= end,
            Builders<Session>
                .Update.Set(x => x.RefreshHash, replacement)
                .Set(x => x.ExpiresAt, end)
                .Set(x => x.PurgeAt, Timestamp.Utc(end)),
            ct
        );
    }

    /// <summary>Deletes sessions for the given user and security stamp.</summary>
    public async Task<long> Revoke(Guid userId, Guid stamp, CancellationToken ct)
    {
        return await DeleteMany(x => x.UserId == userId && x.SecurityStamp == stamp, ct);
    }

    /// <summary>Deletes sessions matching the refresh identifier or session ID.</summary>
    public async Task<long> Logout(string? hash, Guid? sid, CancellationToken ct)
    {
        return await DeleteMany(x => x.RefreshHash == hash || x.Id == sid, ct);
    }
}
