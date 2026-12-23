using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Models.Base;
using static ReadingJourneyApi.Database.Memgraph.GraphMapping;

namespace ReadingJourneyApi.Database.Memgraph;

public sealed class GraphClient(IGraphExecutor executor)
{
    public NodeQuery<T> Match<T>(string alias) where T : GraphNode
    {
        return new(executor, Identifier(alias));
    }
}
