using static GraphMapping;
public sealed class GraphClient(IGraphExecutor executor)
{
    public NodeQuery<T> Match<T>(string alias) where T : GraphNode
    {
        return new(executor, Identifier(alias));
    }
}
