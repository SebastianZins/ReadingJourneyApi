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

    public static Dictionary<string, object> Properties<T>(T node) where T : Entity
    {
        Dictionary<string, object> properties = [];
        foreach (var property in typeof(T).GetProperties())
        {
            // Read-only metadata such as GraphRelationship.Name belongs to the pattern.
            if (property.CanRead && property.CanWrite && property.GetValue(node) is { } value)
                properties.Add(Field(property.Name), Value(value));
        }
        return properties;
    }

    public static T Read<T>(this IRecord row, string alias) => ConvertValue<T>(row[alias]);

    internal static T ConvertValue<T>(object? value)
    {
        if (value is T typed)
            return typed;
        if (value is null)
            return default(T) is null ? default! : throw new InvalidDataException($"Null for {typeof(T).Name}");
        if (value is Neo4j.Driver.IEntity entity)
            value = entity.Properties;
        return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value), Json)
            ?? throw new InvalidDataException($"Cannot map result to {typeof(T).Name}");
    }
}
