using Neo4j.Driver;
using ReadingJourneyApi.Interfaces.Database;

namespace ReadingJourneyApi.Database.Memgraph;

/// <summary>Starts independent queries. Cypher fragments are trusted code. Bind data with WithParams.</summary>
public sealed class GraphClient(IGraphExecutor executor)
{
    public CypherQuery<IRecord> Cypher => new(executor, new(), row => row);

    public CypherQuery<IRecord> Match(string pattern) => Cypher.Match(pattern);
    public CypherQuery<IRecord> Raw(string text, bool write = true) => Cypher.Raw(text, write);
}
