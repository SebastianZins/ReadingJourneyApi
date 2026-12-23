using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Interfaces.Repositories;

public interface IMongoRepository<T> where T : MongoEntity
{
    Task<T?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<bool> ExistsAsync(Guid id, CancellationToken ct);
    Task<long> CountAsync(CancellationToken ct);
    Task CreateAsync(T item, CancellationToken ct);
    Task<bool> UpdateAsync(T item, CancellationToken ct);
    Task<bool> DeleteAsync(Guid id, CancellationToken ct);
}
