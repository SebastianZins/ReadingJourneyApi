using System.Text.Json;
using System.Text.RegularExpressions;
using Neo4j.Driver;
public static class GraphMapping
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static string Identifier(string name) => Regex.IsMatch(name, @"\A[A-Za-z_][A-Za-z0-9_]*\z") ? name : throw new ArgumentException("Invalid graph identifier");
    public static string Field(string property) => Identifier(JsonNamingPolicy.CamelCase.ConvertName(property));
    public static object Value(object value) => value switch { Guid id => id.ToString("D"), Enum e => e.ToString(), _ => value };
    public static Dictionary<string, object> Properties<T>(T node) where T : GraphNode => typeof(T).GetProperties().Where(p => p.CanRead && p.GetValue(node) != null).ToDictionary(p => Field(p.Name), p => Value(p.GetValue(node)!));
    public static T Read<T>(IRecord row, string alias) where T : GraphNode => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(row[alias].As<INode>().Properties), Json) ?? throw new InvalidDataException("Missing node");
}
