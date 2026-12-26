using System.Collections;
using System.Runtime.CompilerServices;

namespace ReadingJourneyApi.Database.Memgraph;

internal static class CypherParameters
{
    internal static IEnumerable<KeyValuePair<string, object?>> Entries(object source)
    {
        if (source is IEnumerable<KeyValuePair<string, object?>> pairs)
            return pairs;
        if (source is IDictionary dictionary)
            return dictionary.Keys.Cast<string>().Select(key =>
                new KeyValuePair<string, object?>(key, dictionary[key]));
        if (source is string or IEnumerable || source.GetType().IsPrimitive)
            throw new ArgumentException("Expected a parameter object or dictionary.", nameof(source));

        return source.GetType().GetProperties()
            .Where(p => p.GetMethod is { IsStatic: false } && p.GetIndexParameters().Length == 0)
            .Select(p => new KeyValuePair<string, object?>(p.Name, p.GetValue(source)));
    }

    internal static object? Bind(object? value) => value switch
    {
        null or string => value,
        byte[] bytes => bytes.ToArray(),
        string[] strings => strings.ToArray(),
        List<string> strings => strings.ToList(),
        IDictionary or IEnumerable<KeyValuePair<string, object?>> =>
            Entries(value).ToDictionary(p => p.Key, p => Bind(p.Value)),
        IEnumerable sequence => sequence.Cast<object?>().Select(Bind).ToArray(),
        _ when value.GetType().IsDefined(typeof(CompilerGeneratedAttribute), false) =>
            Entries(value).ToDictionary(p => p.Key, p => Bind(p.Value)),
        _ => GraphMapping.Value(value),
    };
}
