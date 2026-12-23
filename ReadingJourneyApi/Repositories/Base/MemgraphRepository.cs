using Neo4j.Driver;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.Base;
using static ReadingJourneyApi.Database.Memgraph.GraphMapping;

namespace ReadingJourneyApi.Repositories.Base;

public abstract class MemgraphRepository<T>(IGraphExecutor db, TimeProvider clock)
    : IGraphRepository<T>
    where T : GraphNode
{
    protected IGraphExecutor Executor => db;
    protected readonly GraphClient Client = new(db);
    protected long Now => clock.At();
    private static readonly string Label = Identifier(typeof(T).Name);

    /// <summary>Reads a graph node by its internal ID.</summary>
    public async Task<T?> ById(Guid id, CancellationToken ct)
    {
        return await Client.Match<T>("n").Where(n => n.Id == id).Return().SingleOrDefaultAsync(ct);
    }

    private async Task<bool> Write(
        Guid id,
        string query,
        Dictionary<string, object> args,
        CancellationToken ct
    )
    {
        args["id"] = Value(id);
        return (await db.Run(new(query, args, [new(Label, id)], true), _ => true, ct)).Count > 0;
    }

    public async Task Create(T node, CancellationToken ct)
    {
        node.CreatedAt = node.UpdatedAt = clock.At();
        await Write(
            node.Id,
            $"CREATE (n:{Label}) SET n = $props RETURN n.id",
            new() { { "props", Properties(node) } },
            ct
        );
    }

    /// <summary>Replaces the properties of the node with the matching ID.</summary>
    public async Task<bool> Update(T node, CancellationToken ct)
    {
        node.UpdatedAt = clock.At();
        return await Write(
            node.Id,
            $"MATCH (n:{Label} {{id:$id}}) SET n = $props RETURN n.id",
            new() { { "props", Properties(node) } },
            ct
        );
    }

    /// <summary>Deletes the node with the matching ID.</summary>
    public async Task<bool> Delete(Guid id, CancellationToken ct)
    {
        return await Write(id, $"MATCH (n:{Label} {{id:$id}}) DELETE n RETURN 1", [], ct);
    }

    /// <summary>Upserts an owned node and its relationship atomically, retaining its original creation time.</summary>
    protected async Task MergeRelated<TSource, TRelation>(Guid sourceId, T node, CancellationToken ct)
        where TSource : GraphNode
        where TRelation : GraphRelationship, new()
    {
        string source = Identifier(typeof(TSource).Name);
        string edge = Edge<TRelation>();
        long now = Now;
        Dictionary<string, object> properties = Properties(node);
        properties.Remove("createdAt");
        properties["updatedAt"] = now;
        var command = new GraphCommand(
            $"MATCH (a:{source} {{id:$sourceId}}) MERGE (a)-[:{edge}]->(n:{Label} {{id:$id}}) "
                + "WITH n, coalesce(n.createdAt, $now) AS createdAt "
                + "SET n = $props SET n.createdAt = createdAt RETURN createdAt",
            new() { ["sourceId"] = Value(sourceId), ["id"] = Value(node.Id), ["now"] = now, ["props"] = properties },
            [new(source, sourceId), new(Label, node.Id)],
            true
        );

        List<long> created = await db.Run(command, row => row["createdAt"].As<long>(), ct);
        if (created.Count == 0)
        {
            throw new KeyNotFoundException($"No {source} node exists for this relationship");
        }

        node.CreatedAt = created[0];
        node.UpdatedAt = now;
    }

    /// <summary>Adds or removes a directed relationship between two existing nodes in one write.</summary>
    protected async Task<bool> Link<TTarget, TRelation>(
        Guid from,
        Guid to,
        bool remove,
        CancellationToken ct
    )
        where TTarget : GraphNode
        where TRelation : GraphRelationship, new()
    {
        string target = Identifier(typeof(TTarget).Name);
        string edge = Edge<TRelation>();
        string match = $"MATCH (a:{Label} {{id:$from}}), (b:{target} {{id:$to}}) ";
        string relation = $"(a)-[r:{edge}]->(b)";
        string query =
            match
            + (
                remove
                    ? "MATCH " + relation + " DELETE r"
                    : "MERGE " + relation + " ON CREATE SET r.createdAt=$now SET r.updatedAt=$now"
            )
            + " RETURN 1";
        return (
                await db.Run(
                    new(
                        query,
                        new()
                        {
                            { "from", Value(from) },
                            { "to", Value(to) },
                            { "now", clock.At() },
                        },
                        [new(Label, from), new(target, to)],
                        true
                    ),
                    _ => true,
                    ct
                )
            ).Count > 0;
    }
}
