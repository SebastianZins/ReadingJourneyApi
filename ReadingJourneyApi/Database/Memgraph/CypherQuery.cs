using System.Linq.Expressions;
using Neo4j.Driver;
using ReadingJourneyApi.Interfaces.Database;

namespace ReadingJourneyApi.Database.Memgraph;

internal sealed record CypherState
{
    public string Text { get; init; } = "";
    public Dictionary<string, object> Parameters { get; init; } = [];
    public bool Write { get; init; }
}

/// <summary>A returned Cypher alias. Conversion happens locally after the query runs.</summary>
public readonly struct CypherValue(object? value)
{
    public T As<T>() => GraphMapping.ConvertValue<T>(value);
}

/// <summary>Immutable Cypher clauses with an independent, replaceable result projection.</summary>
public sealed class CypherQuery<T>
{
    private readonly IGraphExecutor executor;
    private readonly CypherState state;
    private readonly Func<IRecord, T> map;

    internal CypherQuery(IGraphExecutor executor, CypherState state, Func<IRecord, T> map)
    {
        this.executor = executor;
        this.state = state;
        this.map = map;
    }

    private CypherQuery<T> Next(CypherState next) => new(executor, next, map);

    private CypherQuery<T> Clause(string keyword, string body, bool write = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        string fragment = keyword.Length == 0 ? body : $"{keyword} {body}";
        return Next(
            state with
            {
                Text = state.Text.Length == 0 ? fragment : $"{state.Text} {fragment}",
                Write = state.Write || write,
            }
        );
    }

    public CypherQuery<T> Match(string pattern) => Clause("MATCH", pattern);

    public CypherQuery<T> OptionalMatch(string pattern) => Clause("OPTIONAL MATCH", pattern);

    public CypherQuery<T> Where(string predicate) => Clause("WHERE", predicate);

    public CypherQuery<T> AndWhere(string predicate) => Clause("AND", predicate);

    public CypherQuery<T> OrWhere(string predicate) => Clause("OR", predicate);

    public CypherQuery<T> With(string expression) => Clause("WITH", expression);

    public CypherQuery<T> Unwind(string expression) => Clause("UNWIND", expression);

    public CypherQuery<T> Call(string procedure, bool write = true) =>
        Clause("CALL", procedure, write);

    public CypherQuery<T> Yield(string columns) => Clause("YIELD", columns);

    public CypherQuery<T> Create(string pattern) => Clause("CREATE", pattern, true);

    public CypherQuery<T> Merge(string pattern) => Clause("MERGE", pattern, true);

    public CypherQuery<T> OnCreateSet(string fields) => Clause("ON CREATE SET", fields, true);

    public CypherQuery<T> OnMatchSet(string fields) => Clause("ON MATCH SET", fields, true);

    public CypherQuery<T> Set(string fields) => Clause("SET", fields, true);

    public CypherQuery<T> Remove(string fields) => Clause("REMOVE", fields, true);

    public CypherQuery<T> Delete(string targets) => Clause("DELETE", targets, true);

    public CypherQuery<T> DetachDelete(string targets) => Clause("DETACH DELETE", targets, true);

    public CypherQuery<T> Union(bool all = false) => Clause("", all ? "UNION ALL" : "UNION");

    public CypherQuery<T> OrderBy(string expression) => Clause("ORDER BY", expression);

    public CypherQuery<T> Skip(int count) => Page("SKIP", count);

    public CypherQuery<T> Limit(int count) => Page("LIMIT", count);

    private CypherQuery<T> Page(string keyword, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return Clause(keyword, count.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Appends arbitrary Cypher. Unknown fragments default to write access.</summary>
    public CypherQuery<T> Raw(string text, bool write = true) => Clause("", text, write);

    public CypherQuery<T> WithParam(string name, object? value) =>
        WithParams(new Dictionary<string, object?> { [name] = value });

    public CypherQuery<T> WithParams(object values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var bound = new Dictionary<string, object>(state.Parameters);
        foreach (var (key, value) in CypherParameters.Entries(values))
            bound.Add(GraphMapping.Identifier(key), CypherParameters.Bind(value)!);
        return Next(state with { Parameters = bound });
    }

    public CypherQuery<T> Return(string columns) => Clause("RETURN", columns);

    /// <summary>
    /// Maps a single returned value, including graph properties, to TResult.
    /// </summary>
    public CypherQuery<TResult> Return<TResult>(string expression) =>
        Return(expression, row =>
            row.Count == 1
                ? GraphMapping.ConvertValue<TResult>(row[0])
                : throw new InvalidOperationException("Use a row mapper for multiple columns.")
        );

    public CypherQuery<TResult> Return<TResult>(
        string columns,
        Func<IRecord, TResult> projection
    ) => Return(columns).Select(projection);

    // Lambda parameter names select existing aliases. The body is ordinary C#.
    private static string Aliases(LambdaExpression expression) =>
        string.Join(", ", expression.Parameters.Select(p => GraphMapping.Identifier(p.Name!)));

    public CypherQuery<TResult> Return<TResult>(Expression<Func<CypherValue, TResult>> selector)
    {
        var project = selector.Compile();
        return Return(Aliases(selector), row => project(new(row[0])));
    }

    public CypherQuery<TResult> Return<TResult>(
        Expression<Func<CypherValue, CypherValue, TResult>> selector
    )
    {
        var project = selector.Compile();
        return Return(Aliases(selector), row => project(new(row[0]), new(row[1])));
    }

    public CypherQuery<TResult> Return<TResult>(
        Expression<Func<CypherValue, CypherValue, CypherValue, TResult>> selector
    )
    {
        var project = selector.Compile();
        return Return(Aliases(selector), row => project(new(row[0]), new(row[1]), new(row[2])));
    }

    public CypherQuery<TResult> Select<TResult>(Func<IRecord, TResult> projection)
    {
        ArgumentNullException.ThrowIfNull(projection);
        return new(executor, state, projection);
    }

    public GraphCommand Build()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(state.Text);
        return new(
            state.Text,
            new(state.Parameters),
            state.Write
        );
    }

    public Task<List<T>> ResultsAsync => ToListAsync();

    public async Task<List<T>> ToListAsync(CancellationToken ct = default) =>
        await executor.Run(Build(), map, ct);

    public async Task<T?> SingleOrDefaultAsync(CancellationToken ct = default) =>
        (await ToListAsync(ct)).SingleOrDefault();

    public async Task<T> SingleAsync(CancellationToken ct = default) =>
        (await ToListAsync(ct)).Single();

    public async Task ExecuteWithoutResultsAsync(CancellationToken ct = default) =>
        await executor.Run(Build(), _ => true, ct);
}
