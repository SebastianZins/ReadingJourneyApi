using System.Linq.Expressions;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Models.Base;
using static ReadingJourneyApi.Database.Memgraph.GraphMapping;

namespace ReadingJourneyApi.Database.Memgraph;

public sealed class RelatedQuery<T>
    where T : GraphNode
{
    private readonly IGraphExecutor executor;
    private readonly string match;
    private readonly string sourceFilter;
    private readonly Dictionary<string, object> parameters;
    private readonly GraphKey sourceKey;
    private readonly string target;
    private readonly string label;
    private readonly List<string> predicates = [];
    private Guid? id;
    private string order = "";
    private int? skip;
    private int? limit;
    private string mutation = "";

    /// <summary>Starts from a validated relationship pattern and the source node's filter and lock.</summary>
    internal RelatedQuery(
        IGraphExecutor executor,
        string match,
        string sourceFilter,
        Dictionary<string, object> parameters,
        GraphKey sourceKey,
        string target,
        string label
    )
    {
        this.executor = executor;
        this.match = match;
        this.sourceFilter = sourceFilter;
        this.parameters = parameters;
        this.sourceKey = sourceKey;
        this.target = target;
        this.label = label;
    }

    /// <summary>Adds a parameterized equality filter on a target property.</summary>
    public RelatedQuery<T> Where<TValue>(Expression<Func<T, TValue>> property, TValue value)
        where TValue : notnull
    {
        string field = Property(property);
        if (field == "id" && value is Guid guid)
        {
            id = guid;
        }

        predicates.Add($"{target}.{field} = {Bind(Value(value))}");
        return this;
    }

    /// <summary>Tests a target property against a parameterized list.</summary>
    public RelatedQuery<T> WhereIn<TValue>(
        Expression<Func<T, TValue>> property,
        IEnumerable<TValue> values
    )
        where TValue : notnull
    {
        predicates.Add(
            $"{target}.{Property(property)} IN {Bind(values.Select(value => Value(value)).ToArray())}"
        );
        return this;
    }

    /// <summary>Matches a case-insensitive substring in any selected string property or list element.</summary>
    public RelatedQuery<T> WhereContains(
        string text,
        Expression<Func<T, List<string>>> collection,
        params Expression<Func<T, string?>>[] properties
    )
    {
        string parameter = Bind(text);
        var matches = properties.Select(property =>
            $"toLower(coalesce({target}.{Property(property)}, '')) CONTAINS toLower({parameter})"
        );
        string list = $"coalesce({target}.{Property(collection)}, [])";
        string any = $"any(entry IN {list} WHERE toLower(entry) CONTAINS toLower({parameter}))";
        predicates.Add("(" + string.Join(" OR ", matches.Append(any)) + ")");
        return this;
    }

    /// <summary>Sorts by a scalar target property and breaks ties by ID for stable pages.</summary>
    public RelatedQuery<T> OrderBy(string property, bool descending = false)
    {
        string field = typeof(T)
            .GetProperties()
            .Where(p =>
                p.PropertyType == typeof(string)
                || !typeof(System.Collections.IEnumerable).IsAssignableFrom(p.PropertyType)
            )
            .Select(p => Field(p.Name))
            .FirstOrDefault(name => name.Equals(property, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException("Unknown sortable node property", nameof(property));
        string direction = descending ? "DESC" : "ASC";
        order = $" ORDER BY {target}.{field} {direction}";
        if (field != "id")
        {
            order += $", {target}.id ASC";
        }

        return this;
    }

    /// <summary>Skips the specified number of results.</summary>
    public RelatedQuery<T> Skip(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        skip = count;
        return this;
    }

    /// <summary>Limits the number of results returned.</summary>
    public RelatedQuery<T> Limit(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        limit = count;
        return this;
    }

    /// <summary>Sets a target property and updates the node timestamp.</summary>
    public RelatedQuery<T> Set<TValue>(
        Expression<Func<T, TValue>> property,
        TValue value,
        long updatedAt
    )
    {
        mutation =
            $" SET {target}.{Property(property)} = {Bind(value is null ? null! : Value(value))}, {target}.updatedAt = {Bind(updatedAt)}";
        return this;
    }

    /// <summary>Deletes matched target nodes and their relationships.</summary>
    public RelatedQuery<T> DetachDelete()
    {
        mutation = $" DETACH DELETE {target}";
        return this;
    }

    /// <summary>Builds the parameterized graph command and includes locks for both sides of the relationship.</summary>
    public GraphCommand Build()
    {
        string filter = string.Join(" AND ", predicates);
        if (sourceFilter.Length > 0)
        {
            filter = filter.Length > 0 ? $"({sourceFilter}) AND {filter}" : sourceFilter;
        }

        string where = filter.Length > 0 ? " WHERE " + filter : "";
        string paging =
            (skip.HasValue ? $" SKIP {skip}" : "") + (limit.HasValue ? $" LIMIT {limit}" : "");
        bool write = mutation.Length > 0;
        string text = write
            ? match + where + mutation + " RETURN 1"
            : match + where + $" RETURN {target}" + order + paging;
        return new(text, new(parameters), [sourceKey, new(label, id)], write);
    }

    /// <summary>Runs the query and maps the returned nodes to the target type.</summary>
    public async Task<List<T>> ToListAsync(CancellationToken ct = default)
    {
        return await executor.Run(Build(), row => Read<T>(row, target), ct);
    }

    /// <summary>Returns at most one matching node and throws if multiple nodes match.</summary>
    public async Task<T?> SingleOrDefaultAsync(CancellationToken ct = default)
    {
        return (await Limit(Math.Min(limit ?? 2, 2)).ToListAsync(ct)).SingleOrDefault();
    }

    /// <summary>Executes the command without returning nodes.</summary>
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        await executor.Run(Build(), _ => true, ct);
    }

    /// <summary>Binds a value to the next query parameter and returns its Cypher placeholder.</summary>
    private string Bind(object value)
    {
        string name = "p" + parameters.Count;
        parameters.Add(name, value);
        return "$" + name;
    }

    /// <summary>Resolves a direct member selection to its Cypher property name.</summary>
    private static string Property<TValue>(Expression<Func<T, TValue>> property)
    {
        return
            property.Body is MemberExpression member && member.Expression == property.Parameters[0]
            ? Field(member.Member.Name)
            : throw new NotSupportedException("Expected a direct node property");
    }
}
