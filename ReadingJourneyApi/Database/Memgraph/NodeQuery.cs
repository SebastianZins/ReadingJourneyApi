using System.Linq.Expressions;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Models.Base;
using static ReadingJourneyApi.Database.Memgraph.GraphMapping;

namespace ReadingJourneyApi.Database.Memgraph;

public sealed class NodeQuery<T>(IGraphExecutor executor, string alias) where T : GraphNode
{
    private readonly string label = Identifier(typeof(T).Name);
    private readonly List<string> predicates = [];
    private readonly Dictionary<string, object> args = [];
    private Guid? id;
    private bool broad;
    private string order = "";
    private int? skip, limit;
    public NodeQuery<T> Where(Expression<Func<T, bool>> expr)
    {
        return predicates.Count == 0 ? Filter("", expr) : throw new InvalidOperationException("Use And or Or");
    }

    public NodeQuery<T> And(Expression<Func<T, bool>> expr)
    {
        return Filter("AND", expr);
    }

    public NodeQuery<T> Or(Expression<Func<T, bool>> expr)
    {
        return Filter("OR", expr);
    }

    private NodeQuery<T> Filter(string op, Expression<Func<T, bool>> expr)
    {
        if (op != "" && predicates.Count == 0)
        {
            throw new InvalidOperationException("Missing Where");
        }

        if (expr.Body is not BinaryExpression b || b.Left is not MemberExpression property || property.Expression != expr.Parameters[0])
        {
            throw new NotSupportedException("Expected node.Property comparison value");
        }

        string symbol = b.NodeType switch { ExpressionType.Equal => "=", ExpressionType.NotEqual => "<>", ExpressionType.LessThan => "<", ExpressionType.LessThanOrEqual => "<=", ExpressionType.GreaterThan => ">", ExpressionType.GreaterThanOrEqual => ">=", _ => throw new NotSupportedException() };
        object? value = Expression.Lambda<Func<object?>>(Expression.Convert(b.Right, typeof(object))).Compile()();
        string field = Field(property.Member.Name);
        string key = "p" + args.Count;
        if (value is null)
        {
            throw new NotSupportedException("Null comparison");
        }

        if (op == "OR")
        {
            broad = true;
        }

        if (field == "id" && symbol == "=" && value is Guid guid)
        {
            id = guid;
        }

        args.Add(key, Value(value));
        predicates.Add((op == "" ? "" : op + " ") + alias + "." + field + " " + symbol + " $" + key);
        return this;
    }
    public NodeQuery<T> OrderBy<TValue>(Expression<Func<T, TValue>> expr, bool descending = false)
    {
        if (expr.Body is not MemberExpression member || member.Expression != expr.Parameters[0])
        {
            throw new NotSupportedException();
        }

        order = " ORDER BY " + alias + "." + Field(member.Member.Name) + (descending ? " DESC" : " ASC");
        return this;
    }
    public NodeQuery<T> OrderByDescending<TValue>(Expression<Func<T, TValue>> expr)
    {
        return OrderBy(expr, true);
    }

    public NodeQuery<T> Skip(int count) { ArgumentOutOfRangeException.ThrowIfNegative(count); skip = count; return this; }
    public NodeQuery<T> Limit(int count) { ArgumentOutOfRangeException.ThrowIfNegative(count); limit = count; return this; }
    public NodeQuery<T> Return()
    {
        return this;
    }

    public NodeQuery<T> Return(string name)
    {
        return name == alias ? this : throw new ArgumentException("Unknown node alias");
    }

    /// <summary>Traverses one outgoing relationship to a typed target node.</summary>
    public RelatedQuery<TTarget> Outgoing<TEdge, TTarget>(string target)
        where TEdge : GraphRelationship, new()
        where TTarget : GraphNode
    {
        return Related<TEdge, TTarget>(target, false);
    }

    /// <summary>Traverses one incoming relationship to a typed target node.</summary>
    public RelatedQuery<TTarget> Incoming<TEdge, TTarget>(string target)
        where TEdge : GraphRelationship, new()
        where TTarget : GraphNode
    {
        return Related<TEdge, TTarget>(target, true);
    }

    /// <summary>Builds a traversal from the current source filter without applying paging to the source.</summary>
    private RelatedQuery<TTarget> Related<TEdge, TTarget>(string target, bool incoming)
        where TEdge : GraphRelationship, new()
        where TTarget : GraphNode
    {
        if (order != "" || skip != null || limit != null || target == alias)
        {
            throw new InvalidOperationException("Use distinct aliases and traverse before paging");
        }

        string edge = Edge<TEdge>();
        string targetLabel = Identifier(typeof(TTarget).Name);
        string link = incoming ? "<-[:" + edge + "]-" : "-[:" + edge + "]->";
        string match = $"MATCH ({Identifier(alias)}:{label}){link}({Identifier(target)}:{targetLabel})";
        return new(executor, match, string.Join(" ", predicates), new(args), new(label, broad ? null : id), target, targetLabel);
    }
    public GraphCommand Build()
    {
        string name = Identifier(alias);
        string text = $"MATCH ({name}:{label})" + (predicates.Count == 0 ? "" : " WHERE " + string.Join(" ", predicates)) + " RETURN " + name + order;
        if (skip.HasValue)
        {
            text += " SKIP " + skip;
        }

        if (limit.HasValue)
        {
            text += " LIMIT " + limit;
        }

        return new(text, new(args), [new(label, broad ? null : id)]);
    }
    /// <summary>Executes the node query and maps the returned records.</summary>
    public async Task<List<T>> ToListAsync(CancellationToken ct = default)
    {
        return await executor.Run(Build(), row => Read<T>(row, alias), ct);
    }

    /// <summary>Returns at most one node and checks for duplicate matches.</summary>
    public async Task<T?> SingleOrDefaultAsync(CancellationToken ct = default)
    {
        return (await Limit(Math.Min(limit ?? 2, 2)).ToListAsync(ct)).SingleOrDefault();
    }
}
