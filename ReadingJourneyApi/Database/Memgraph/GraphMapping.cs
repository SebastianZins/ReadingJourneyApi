using Neo4j.Driver;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Database.Memgraph;

public static class GraphMapping
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };
    public static string Identifier(string name)
    {
        return Regex.IsMatch(name, @"\A[A-Za-z_][A-Za-z0-9_]*\z") ? name : throw new ArgumentException("Invalid graph identifier");
    }

    public static string Field(string property)
    {
        return Identifier(JsonNamingPolicy.CamelCase.ConvertName(property));
    }

    /// <summary>Validates the relationship name supplied by the graph model.</summary>
    public static string Edge<TRelation>() where TRelation : GraphRelationship, new()
    {
        return Identifier(new TRelation().Name);
    }

    public static object Value(object value)
    {
        return value switch { Guid id => id.ToString("D"), Enum e => e.ToString(), _ => value };
    }

    public static Dictionary<string, object> Properties<T>(T node) where T : GraphNode
    {
        return typeof(T).GetProperties().Where(p => p.CanRead && p.GetValue(node) != null).ToDictionary(p => Field(p.Name), p => Value(p.GetValue(node)!));
    }

    public static T Read<T>(IRecord row, string alias) where T : GraphNode
    {
        return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(row[alias].As<INode>().Properties), Json) ?? throw new InvalidDataException("Missing node");
    }
}
