using System.Collections;
using Neo4j.Driver;
using ReadingJourneyApi.Interfaces.Database;

namespace ReadingJourneyApi.Tests;

/// <summary>Captures graph commands and runs their real result mappers against supplied records.</summary>
internal class GraphTestExecutor(params IRecord[] rows) : IGraphExecutor
{
    public List<GraphCommand> Commands { get; } = [];
    public CancellationToken LastToken { get; private set; }

    /// <inheritdoc/>
    public Task<List<T>> Run<T>(GraphCommand command, Func<IRecord, T> map, CancellationToken ct)
    {
        Commands.Add(command);
        LastToken = ct;
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(rows.Select(map).ToList());
    }

    /// <summary>Creates a record with one column, as returned by the queries under test.</summary>
    public static IRecord Row(string column, object value)
    {
        return new TestRecord(new() { [column] = value });
    }

    public static IRecord Row(Dictionary<string, object?> values) => new TestRecord(values);

    /// <summary>Creates a record containing a node with Bolt-style graph property values.</summary>
    public static IRecord NodeRow(string alias, Dictionary<string, object> properties)
    {
        return Row(alias, new TestNode(properties));
    }

    public static IRecord LibraryRow(Dictionary<string, object> book, Dictionary<string, object>? data = null)
    {
        return Row(new() { ["item"] = new TestNode(book), ["userData"] = data ?? [] });
    }

    private class TestRecord(Dictionary<string, object?> values) : IRecord
    {
        public object? this[int index] => values.Values.ElementAt(index);
        public object? this[string key] => values[key];
        public IReadOnlyList<string> Keys => [.. values.Keys];
        public IReadOnlyDictionary<string, object?> Values => values;
        public int Count => values.Count;
        IEnumerable<string> IReadOnlyDictionary<string, object?>.Keys => values.Keys;
        IEnumerable<object?> IReadOnlyDictionary<string, object?>.Values => values.Values;

        public bool ContainsKey(string key) => values.ContainsKey(key);
        public bool TryGetValue(string key, out object? value) => values.TryGetValue(key, out value);
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => values.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public T Get<T>(string key) => this[key].As<T>();

        public bool TryGet<T>(string key, out T value)
        {
            bool found = values.TryGetValue(key, out object? raw);
            value = found ? raw.As<T>() : default!;
            return found;
        }

        public T GetCaseInsensitive<T>(string key) => Get<T>(FindKey(key));

        public bool TryGetCaseInsensitive<T>(string key, out T value) => TryGet(FindKey(key), out value);

        private string FindKey(string key)
        {
            return Keys.FirstOrDefault(candidate => candidate.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? key;
        }
    }

    private class TestNode(Dictionary<string, object> properties) : INode
    {
        public long Id => 1;
        public string ElementId => "node-1";
        public IReadOnlyList<string> Labels => [];
        public IReadOnlyDictionary<string, object> Properties => properties;
        public object this[string key] => properties[key];

        public T Get<T>(string key) => this[key].As<T>();

        public bool TryGet<T>(string key, out T value)
        {
            bool found = properties.TryGetValue(key, out object? raw);
            value = found ? raw.As<T>() : default!;
            return found;
        }

        public bool Equals(INode? other) => ReferenceEquals(this, other);
    }
}
