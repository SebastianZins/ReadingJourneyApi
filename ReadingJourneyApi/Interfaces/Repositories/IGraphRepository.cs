using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Interfaces.Repositories;

public interface IGraphRepository<T> where T : GraphNode
{
    Task<T?> ById(Guid id, CancellationToken ct);
    Task Create(T node, CancellationToken ct);
    Task<bool> Update(T node, CancellationToken ct);
    Task<bool> Delete(Guid id, CancellationToken ct);
}
