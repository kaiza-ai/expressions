using System.Collections;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Kaiza.Expressions;

public enum ValueKind
{
    Null, Boolean, Integer, Decimal, String, DateTime, Duration, Array, Object
}

/// <summary>An immutable expression value. Equality is structural and includes the value kind.</summary>
[JsonConverter(typeof(ValueJsonConverter))]
public abstract record Value
{
    private Value() { }

    public ValueKind Kind => ValueType;
    private protected abstract ValueKind ValueType { get; }

    public static Value Null { get; } = new NullValue();
    public static BooleanValue True { get; } = new(true);
    public static BooleanValue False { get; } = new(false);

    private sealed record NullValue : Value
    {
        private protected override ValueKind ValueType => ValueKind.Null;
    }

    public sealed record BooleanValue : Value
    {
        internal BooleanValue(bool data) => Data = data;
        public bool Data { get; }
        private protected override ValueKind ValueType => ValueKind.Boolean;
    }

    public sealed record IntegerValue(long Data) : Value
    {
        private protected override ValueKind ValueType => ValueKind.Integer;
    }

    public sealed record DecimalValue(decimal Data) : Value
    {
        private protected override ValueKind ValueType => ValueKind.Decimal;
    }

    public sealed record StringValue : Value
    {
        public StringValue(string data) => Data = data ?? throw new ArgumentNullException(nameof(data));
        public string Data { get; }
        private protected override ValueKind ValueType => ValueKind.String;
    }

    public sealed record DateTimeValue(DateTimeOffset Data) : Value
    {
        private protected override ValueKind ValueType => ValueKind.DateTime;
    }

    public sealed record DurationValue(TimeSpan Data) : Value
    {
        private protected override ValueKind ValueType => ValueKind.Duration;
    }

    public sealed record ArrayValue : Value
    {
        internal ArrayValue(ImmutableArray<Value> data) => Data = data;
        public ImmutableArray<Value> Data { get; }
        private protected override ValueKind ValueType => ValueKind.Array;

        public bool Equals(ArrayValue? other) =>
            other is not null && (Data == other.Data || Data.AsSpan().SequenceEqual(other.Data.AsSpan()));

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Kind);
            foreach (Value item in Data)
                hash.Add(item);
            return hash.ToHashCode();
        }
    }

    public sealed record ObjectValue : Value
    {
        internal ObjectValue(ImmutableDictionary<string, Value> data) => Data = data;
        public ImmutableDictionary<string, Value> Data { get; }
        private protected override ValueKind ValueType => ValueKind.Object;

        /// <summary>Returns an object with a property added or replaced.</summary>
        public ObjectValue Set(string key, Value value) =>
            new(Data.SetItem(key, value ?? throw new ArgumentNullException(nameof(value))));

        public bool Equals(ObjectValue? other) =>
            other is not null && (ReferenceEquals(Data, other.Data) ||
                (Data.Count == other.Data.Count &&
                 Data.All(pair => other.Data.TryGetValue(pair.Key, out Value? value) && pair.Value == value)));

        public override int GetHashCode()
        {
            int properties = 0;
            foreach (var (key, value) in Data)
                properties ^= HashCode.Combine(StringComparer.Ordinal.GetHashCode(key), value);
            return HashCode.Combine(Kind, Data.Count, properties);
        }
    }

    public static BooleanValue From(bool value) => value ? True : False;
    public static IntegerValue From(long value) => new(value);
    public static DecimalValue From(decimal value) => new(value);
    public static Value From(string? value) => value is null ? Null : new StringValue(value);
    public static IntegerValue From(ulong value) => From(checked((long)value));
    public static DateTimeValue From(DateTimeOffset value) => new(value);
    public static DateTimeValue From(DateTime value) => new(new DateTimeOffset(
        value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value));
    public static DateTimeValue From(DateOnly value) => From(value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
    public static DurationValue From(TimeSpan value) => new(value);

    public static ArrayValue Array(IEnumerable<Value> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return new ArrayValue([.. values.Select(RequireValue)]);
    }

    public static ObjectValue Object(IEnumerable<KeyValuePair<string, Value>> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var result = ImmutableDictionary.CreateBuilder<string, Value>(StringComparer.Ordinal, ReferenceEqualityComparer.Instance);
        foreach (var (key, value) in properties)
            result.Add(key, RequireValue(value));
        return new ObjectValue(result.ToImmutable());
    }

    /// <summary>Converts a string-keyed dictionary without using reflection on its entries.</summary>
    public static ObjectValue FromDictionary<T>(IEnumerable<KeyValuePair<string, T>> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return FromProperties(properties, new HashSet<object>(ReferenceEqualityComparer.Instance));
    }

    /// <summary>Converts supported CLR values and snapshots collections recursively.</summary>
    public static Value From(object? value) => FromClr(value, new HashSet<object>(ReferenceEqualityComparer.Instance));

    private static Value FromClr(object? value, HashSet<object> active)
    {
        return value switch
        {
            null => Null,
            Value typed => typed,
            bool boolean => From(boolean),
            string text => From(text),
            byte or sbyte or short or ushort or int or uint or long or ulong => From(Convert.ToInt64(value)),
            char codeUnit => From((long)codeUnit),
            nint integer => From((long)integer),
            nuint integer => From(checked((long)integer)),
            Int128 integer => From(checked((long)integer)),
            UInt128 integer => From(checked((long)integer)),
            decimal number => From(number),
            Half number => FromFloating((float)number),
            float number => FromFloating(number),
            double number => FromFloating(number),
            DateOnly date => From(date),
            DateTime date => From(date),
            DateTimeOffset date => From(date),
            TimeSpan duration => From(duration),
            JsonElement element => ValueJsonConverter.ReadNative(element),
            JsonDocument document => ValueJsonConverter.ReadNative(document.RootElement),
            JsonNode node => ValueJsonConverter.ReadNative(JsonSerializer.SerializeToElement(node)),
            System.Array { Rank: not 1 } => throw new ArgumentException("Only one-dimensional CLR arrays are supported."),
            IEnumerable<KeyValuePair<string, Value>> properties => FromProperties(properties, active),
            IEnumerable<KeyValuePair<string, object?>> properties => FromProperties(properties, active),
            IDictionary dictionary => ConvertCollection(dictionary, active, () =>
            {
                var result = ImmutableDictionary.CreateBuilder<string, Value>(StringComparer.Ordinal, ReferenceEqualityComparer.Instance);
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (entry.Key is not string key)
                        throw new ArgumentException("Object keys must be strings.");
                    result.Add(key, FromClr(entry.Value, active));
                }
                return new ObjectValue(result.ToImmutable());
            }),
            IEnumerable items => ConvertCollection(items, active, () =>
            {
                var result = ImmutableArray.CreateBuilder<Value>();
                foreach (object? item in items)
                    result.Add(FromClr(item, active));
                return new ArrayValue(result.ToImmutable());
            }),
            _ => throw new ArgumentException($"CLR type '{value.GetType().FullName}' cannot be converted to a Value.")
        };
    }

    private static ObjectValue FromProperties<T>(IEnumerable<KeyValuePair<string, T>> properties, HashSet<object> active) =>
        ConvertCollection(properties, active, () => Object(properties.Select(pair =>
            KeyValuePair.Create(pair.Key, FromClr(pair.Value, active)))));

    private static T ConvertCollection<T>(object source, HashSet<object> active, Func<T> convert)
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new ArgumentException("The CLR collection is too deeply nested.");
        if (!active.Add(source))
            throw new ArgumentException("Cyclic CLR collections cannot be converted to a Value.");
        try
        {
            return convert();
        }
        finally
        {
            active.Remove(source);
        }
    }

    private static DecimalValue FromFloating(double number)
    {
        if (!double.IsFinite(number))
            throw new ArgumentOutOfRangeException(nameof(number), "A floating-point value must be finite.");
        return From((decimal)number);
    }

    private static DecimalValue FromFloating(float number)
    {
        if (!float.IsFinite(number))
            throw new ArgumentOutOfRangeException(nameof(number), "A floating-point value must be finite.");
        return From((decimal)number);
    }

    internal static Value RequireValue(Value value) => value ?? throw new ArgumentNullException(nameof(value));
}
