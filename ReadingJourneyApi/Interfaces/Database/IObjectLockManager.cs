namespace ReadingJourneyApi.Interfaces.Database;

public readonly record struct GraphKey(string Label, Guid? Id = null);
public interface IObjectLockManager
{
    Task<IDisposable> AcquireAsync(IEnumerable<GraphKey> keys, bool write, CancellationToken ct);
}
