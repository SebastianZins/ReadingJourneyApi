namespace ReadingJourneyApi.Interfaces.Database;

public interface IGraphExecutor
{
    Task<List<T>> Run<T>(
        GraphCommand command,
        Func<Neo4j.Driver.IRecord, T> map,
        CancellationToken ct
    );
}

public sealed record GraphCommand(
    string Text,
    Dictionary<string, object> Parameters,
    GraphKey[] Keys,
    bool Write = false
);
