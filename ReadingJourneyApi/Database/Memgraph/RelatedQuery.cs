public sealed class RelatedQuery<T>(IGraphExecutor executor, GraphCommand command, string target) where T : GraphNode
{
    public GraphCommand Build() => command;
    public Task<List<T>> ToListAsync(CancellationToken ct = default) => executor.Run(command, row => GraphMapping.Read<T>(row, target), ct);
}
