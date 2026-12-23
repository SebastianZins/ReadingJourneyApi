using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Database.Memgraph;

public sealed class RelatedQuery<T>(IGraphExecutor executor, GraphCommand command, string target) where T : GraphNode
{
    public GraphCommand Build()
    {
        return command;
    }

    public Task<List<T>> ToListAsync(CancellationToken ct = default)
    {
        return executor.Run(command, row => GraphMapping.Read<T>(row, target), ct);
    }
}
