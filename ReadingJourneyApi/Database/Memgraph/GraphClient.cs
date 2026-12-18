using System.Linq.Expressions;
using static GraphMapping;
public sealed class GraphClient(IGraphExecutor executor)
{
    public NodeQuery<T> Match<T>(string alias) where T : GraphNode => new(executor, Identifier(alias));
}
public sealed class NodeQuery<T>(IGraphExecutor executor, string alias) where T : GraphNode
{
    readonly string label = Identifier(typeof(T).Name);
    readonly List<string> predicates = [];
    readonly Dictionary<string, object> args = [];
    Guid? id;
    bool broad;
    string order = "";
    int? skip, limit;
    public NodeQuery<T> Where(Expression<Func<T, bool>> expr) => predicates.Count == 0 ? Filter("", expr) : throw new InvalidOperationException("Use And or Or");
    public NodeQuery<T> And(Expression<Func<T, bool>> expr) => Filter("AND", expr);
    public NodeQuery<T> Or(Expression<Func<T, bool>> expr) => Filter("OR", expr);
    NodeQuery<T> Filter(string op, Expression<Func<T, bool>> expr)
    {
        if (op != "" && predicates.Count == 0) throw new InvalidOperationException("Missing Where");
        if (expr.Body is not BinaryExpression b || b.Left is not MemberExpression property || property.Expression != expr.Parameters[0]) throw new NotSupportedException("Expected node.Property comparison value");
        string symbol = b.NodeType switch { ExpressionType.Equal => "=", ExpressionType.NotEqual => "<>", ExpressionType.LessThan => "<", ExpressionType.LessThanOrEqual => "<=", ExpressionType.GreaterThan => ">", ExpressionType.GreaterThanOrEqual => ">=", _ => throw new NotSupportedException() };
        var value = Expression.Lambda<Func<object?>>(Expression.Convert(b.Right, typeof(object))).Compile()();
        string field = Field(property.Member.Name);
        string key = "p" + args.Count;
        if (value is null) throw new NotSupportedException("Null comparison");
        if (op == "OR") broad = true;
        if (field == "id" && symbol == "=" && value is Guid guid) id = guid;
        args.Add(key, Value(value));
        predicates.Add((op == "" ? "" : op + " ") + alias + "." + field + " " + symbol + " $" + key);
        return this;
    }
    public NodeQuery<T> OrderBy<TValue>(Expression<Func<T, TValue>> expr, bool descending = false)
    {
        if (expr.Body is not MemberExpression member || member.Expression != expr.Parameters[0]) throw new NotSupportedException();
        order = " ORDER BY " + alias + "." + Field(member.Member.Name) + (descending ? " DESC" : " ASC");
        return this;
    }
    public NodeQuery<T> OrderByDescending<TValue>(Expression<Func<T, TValue>> expr) => OrderBy(expr, true);
    public NodeQuery<T> Skip(int count) { ArgumentOutOfRangeException.ThrowIfNegative(count); skip = count; return this; }
    public NodeQuery<T> Limit(int count) { ArgumentOutOfRangeException.ThrowIfNegative(count); limit = count; return this; }
    public NodeQuery<T> Return() => this;
    public NodeQuery<T> Return(string name) => name == alias ? this : throw new ArgumentException("Unknown node alias");
    public RelatedQuery<TTarget> Outgoing<TEdge, TTarget>(string target) where TTarget : GraphNode => Related<TEdge, TTarget>(target, false);
    public RelatedQuery<TTarget> Incoming<TEdge, TTarget>(string target) where TTarget : GraphNode => Related<TEdge, TTarget>(target, true);
    RelatedQuery<TTarget> Related<TEdge, TTarget>(string target, bool incoming) where TTarget : GraphNode
    {
        if (order != "" || skip != null || limit != null || target == alias) throw new InvalidOperationException("Use distinct aliases and traverse before paging");
        var command = Build();
        var pattern = "MATCH (" + alias + ":" + label + ")";
        var edge = Identifier(System.Text.Json.JsonNamingPolicy.SnakeCaseUpper.ConvertName(typeof(TEdge).Name));
        var targetLabel = Identifier(typeof(TTarget).Name);
        var link = incoming ? "<-[:" + edge + "]-" : "-[:" + edge + "]->";
        var text = pattern + link + "(" + Identifier(target) + ":" + targetLabel + ")" + command.Text[pattern.Length..command.Text.LastIndexOf(" RETURN ", StringComparison.Ordinal)] + " RETURN " + target;
        return new(executor, new(text, command.Parameters, [.. command.Keys, new(targetLabel)]), target);
    }
    public GraphCommand Build()
    {
        var name = Identifier(alias);
        var text = $"MATCH ({name}:{label})" + (predicates.Count == 0 ? "" : " WHERE " + string.Join(" ", predicates)) + " RETURN " + name + order;
        if (skip.HasValue) text += " SKIP " + skip;
        if (limit.HasValue) text += " LIMIT " + limit;
        return new(text, new(args), [new(label, broad ? null : id)]);
    }
    public Task<List<T>> ToListAsync(CancellationToken ct = default) => executor.Run(Build(), row => Read<T>(row, alias), ct);
    public async Task<T?> SingleOrDefaultAsync(CancellationToken ct = default) => (await Limit(Math.Min(limit ?? 2, 2)).ToListAsync(ct)).SingleOrDefault();
}
