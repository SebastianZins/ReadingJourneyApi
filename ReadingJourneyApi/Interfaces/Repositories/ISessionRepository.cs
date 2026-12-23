using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Interfaces.Repositories;

public interface ISessionRepository : IMongoRepository<Session>
{
    Task<Session?> ForRefresh(string hash, CancellationToken ct);
    Task<Session?> Rotate(string hash, string replacement, long end, CancellationToken ct);
    Task<long> Revoke(Guid userId, Guid stamp, CancellationToken ct);
    Task<long> Logout(string? hash, Guid? sid, CancellationToken ct);
}
