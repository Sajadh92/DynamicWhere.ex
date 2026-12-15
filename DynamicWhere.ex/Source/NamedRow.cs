using System.Dynamic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DynamicWhere.ex.Source;

/// <summary>
/// A result row that holds its columns by name, in place of a type emitted for them.
/// </summary>
/// <remarks>
/// Handed back only where <see cref="CallerNames"/> ran a query under stand-in names. Read through
/// <c>dynamic</c>, by an index of the column's name, or as JSON, it is the row an emitted type would have been:
/// the same columns in the same order, named by the serializer's own naming policy. What it does not have is a
/// property per column for reflection to find.
/// </remarks>
[JsonConverter(typeof(Converter))]
internal sealed class NamedRow : DynamicObject
{
    private readonly List<Column> _columns;

    internal NamedRow(List<Column> columns) => _columns = columns;

    /// <summary>One column: its name, the type it was declared with, and what this row holds in it.</summary>
    internal readonly record struct Column(string Name, Type Type, object? Value);

    /// <inheritdoc />
    public override IEnumerable<string> GetDynamicMemberNames() => _columns.Select(column => column.Name);

    /// <inheritdoc />
    public override bool TryGetMember(GetMemberBinder binder, out object? result) =>
        TryGet(binder.Name, binder.IgnoreCase, out result);

    /// <inheritdoc />
    public override bool TryGetIndex(GetIndexBinder binder, object[] indexes, out object? result)
    {
        result = null;

        // An emitted row answers null for a name it does not have, and so does this one.
        return indexes.Length == 1 && indexes[0] is string name && (TryGet(name, ignoreCase: false, out result) || true);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is NamedRow other && _columns.SequenceEqual(other._columns);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        HashCode hash = new();

        _columns.ForEach(column => hash.Add(column));

        return hash.ToHashCode();
    }

    /// <inheritdoc />
    public override string ToString() =>
        $"{{ {string.Join(", ", _columns.Select(column => $"{column.Name} = {column.Value}"))} }}";

    private bool TryGet(string name, bool ignoreCase, out object? value)
    {
        StringComparison comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        int at = _columns.FindIndex(column => string.Equals(column.Name, name, comparison));

        value = at < 0 ? null : _columns[at].Value;

        return at >= 0;
    }

    /// <summary>Writes a row as the serializer writes an object with a property per column.</summary>
    private sealed class Converter : JsonConverter<NamedRow>
    {
        public override NamedRow Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException("A result row is written and never read.");

        public override void Write(Utf8JsonWriter writer, NamedRow value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();

            foreach (Column column in value._columns)
            {
                if (Ignored(column, options.DefaultIgnoreCondition))
                {
                    continue;
                }

                writer.WritePropertyName(options.PropertyNamingPolicy?.ConvertName(column.Name) ?? column.Name);
                JsonSerializer.Serialize(writer, column.Value, column.Type, options);
            }

            writer.WriteEndObject();
        }

        // Zero is the default of a column declared int and not of one declared int?, whose default is null.
        private static bool Ignored(Column column, JsonIgnoreCondition condition) => condition switch
        {
            JsonIgnoreCondition.WhenWritingNull => column.Value is null,
            JsonIgnoreCondition.WhenWritingDefault => Equals(
                column.Value, column.Type.IsValueType ? Activator.CreateInstance(column.Type) : null),
            _ => false
        };
    }
}
