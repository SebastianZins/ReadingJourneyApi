using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.Base;
using static ReadingJourneyApi.Database.Memgraph.GraphMapping;

namespace ReadingJourneyApi.Repositories.Base;

public abstract class MemgraphRepository<T>(IGraphExecutor db, TimeProvider clock) : IGraphRepository<T> where T : GraphNode
{
    protected IGraphExecutor Executor => db;
    protected readonly GraphClient Client = new(db);
    private static readonly string Label = Identifier(typeof(T).Name);
    public Task<T?> ById(Guid id, CancellationToken ct)
    {
        return Client.Match<T>("n").Where(n => n.Id == id).Return().SingleOrDefaultAsync(ct);
    }

    private async Task<bool> Write(Guid id, string query, Dictionary<string, object> args, CancellationToken ct)
    {
        args["id"] = Value(id);
        return (await db.Run(new(query, args, [new(Label, id)], true), _ => true, ct)).Count > 0;
    }
    public async Task Create(T node, CancellationToken ct)
    {
        node.CreatedAt = node.UpdatedAt = clock.At();
        await Write(node.Id, $"CREATE (n:{Label}) SET n = $props RETURN n.id", new() { { "props", Properties(node) } }, ct);
    }
    public Task<bool> Update(T node, CancellationToken ct)
    {
        node.UpdatedAt = clock.At();
        return Write(node.Id, $"MATCH (n:{Label} {{id:$id}}) SET n = $props RETURN n.id", new() { { "props", Properties(node) } }, ct);
    }
    public Task<bool> Delete(Guid id, CancellationToken ct)
    {
        return Write(id, $"MATCH (n:{Label} {{id:$id}}) DELETE n RETURN 1", [], ct);
    }

    protected async Task<bool> Link<TTarget, TRelation>(Guid from, Guid to, bool remove, CancellationToken ct) where TTarget : GraphNode
    {
        string target = Identifier(typeof(TTarget).Name);
        string edge = Identifier(System.Text.Json.JsonNamingPolicy.SnakeCaseUpper.ConvertName(typeof(TRelation).Name));
        string match = $"MATCH (a:{Label} {{id:$from}}), (b:{target} {{id:$to}}) ";
        string relation = $"(a)-[r:{edge}]->(b)";
        string query = match + (remove ? "MATCH " + relation + " DELETE r" : "MERGE " + relation + " ON CREATE SET r.createdAt=$now SET r.updatedAt=$now") + " RETURN 1";
        return (await db.Run(new(query, new() { { "from", Value(from) }, { "to", Value(to) }, { "now", clock.At() } }, [new(Label, from), new(target, to)], true), _ => true, ct)).Count > 0;
    }
}
