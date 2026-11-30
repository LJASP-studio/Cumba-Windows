using System.Collections;
using System.Text.Json.Nodes;

namespace Cumba.Core.Settings;

/// <summary>
/// Settings keys a record doesn't name, kept as JSON. It never changes: <see cref="With"/>
/// returns a new bag. Bags compare by their contents, so settings records stay equal when
/// nothing in them changed.
/// </summary>
public sealed class JsonBag : IEnumerable<KeyValuePair<string, JsonNode?>>, IEquatable<JsonBag>
{
    private readonly JsonObject values;

    private JsonBag(JsonObject values)
    {
        this.values = values;
    }

    public static JsonBag Empty { get; } = new(new JsonObject());

    /// <summary>A bag holding copies of these values.</summary>
    public static JsonBag From(IEnumerable<KeyValuePair<string, JsonNode?>> pairs) =>
        new(new JsonObject(pairs.Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone()))));

    /// <summary>The stored value; don't change it, copy it with DeepClone first.</summary>
    public JsonNode? this[string key] => values.TryGetPropertyValue(key, out var value) ? value : null;

    public int Count => values.Count;

    /// <summary>A copy with one key set; null removes it.</summary>
    public JsonBag With(string key, JsonNode? value)
    {
        var next = (JsonObject)values.DeepClone();
        if (value is null)
        {
            next.Remove(key);
        }
        else
        {
            next[key] = value.Parent is null ? value : value.DeepClone();
        }
        return new JsonBag(next);
    }

    public IEnumerator<KeyValuePair<string, JsonNode?>> GetEnumerator() => values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Equals(JsonBag? other) => other is not null && JsonNode.DeepEquals(values, other.values);

    public override bool Equals(object? obj) => Equals(obj as JsonBag);

    public override int GetHashCode() => values.Count;
}
