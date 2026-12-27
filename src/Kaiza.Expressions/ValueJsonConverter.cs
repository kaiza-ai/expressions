using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kaiza.Expressions;

/// <summary>Reads and writes values as native JSON, or as tagged JSON for exact kind preservation.</summary>
public sealed class ValueJsonConverter(bool preserveTypes) : JsonConverter<Value>
{
    public ValueJsonConverter() : this(false) { }

    public override bool HandleNull => true;

    public override Value Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using JsonDocument document = JsonDocument.ParseValue(ref reader);
        return preserveTypes ? ReadTagged(document.RootElement) : ReadNative(document.RootElement);
    }

    public override void Write(Utf8JsonWriter writer, Value value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(value);
        WriteValue(writer, value);
    }

    internal static Value ReadNative(JsonElement element)
    {
        EnsureReadStack();
        return element.ValueKind switch
        {
            JsonValueKind.Null => Value.Null,
            JsonValueKind.True => Value.True,
            JsonValueKind.False => Value.False,
            JsonValueKind.String => Value.From(element.GetString()),
            JsonValueKind.Number when element.TryGetInt64(out long integer) => Value.From(integer),
            JsonValueKind.Number when element.TryGetDecimal(out decimal number) => Value.From(number),
            JsonValueKind.Array => Value.Array(element.EnumerateArray().Select(ReadNative)),
            JsonValueKind.Object => ReadObject(element, ReadNative),
            _ => throw new JsonException($"Cannot represent this JSON {element.ValueKind} as a Value.")
        };
    }

    private static Value ReadTagged(JsonElement element)
    {
        EnsureReadStack();
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != 2 ||
            element[0].ValueKind != JsonValueKind.String)
            throw new JsonException("A tagged value must contain a kind and a payload.");

        JsonElement payload = element[1];
        return element[0].GetString() switch
        {
            nameof(ValueKind.Null) when payload.ValueKind == JsonValueKind.Null => Value.Null,
            nameof(ValueKind.Boolean) when payload.ValueKind is JsonValueKind.False or JsonValueKind.True =>
                Value.From(payload.GetBoolean()),
            nameof(ValueKind.String) when payload.ValueKind == JsonValueKind.String => Value.From(payload.GetString()),
            nameof(ValueKind.Integer) when payload.ValueKind == JsonValueKind.Number &&
                payload.TryGetInt64(out long integer) => Value.From(integer),
            nameof(ValueKind.Decimal) when payload.ValueKind == JsonValueKind.Number &&
                payload.TryGetDecimal(out decimal number) => Value.From(number),
            nameof(ValueKind.DateTime) when payload.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParseExact(payload.GetString(), "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out DateTimeOffset date) => Value.From(date),
            nameof(ValueKind.Duration) when payload.ValueKind == JsonValueKind.String &&
                TimeSpan.TryParseExact(payload.GetString(), "c", CultureInfo.InvariantCulture, out TimeSpan duration) =>
                Value.From(duration),
            nameof(ValueKind.Array) when payload.ValueKind == JsonValueKind.Array =>
                Value.Array(payload.EnumerateArray().Select(ReadTagged)),
            nameof(ValueKind.Object) when payload.ValueKind == JsonValueKind.Object => ReadObject(payload, ReadTagged),
            _ => throw new JsonException("The tagged value has an invalid kind or payload.")
        };
    }

    private static void EnsureReadStack()
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new JsonException("The JSON value is too deeply nested.");
    }

    private static Value ReadObject(JsonElement element, Func<JsonElement, Value> read)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        return Value.Object(element.EnumerateObject().Select(property =>
        {
            if (!keys.Add(property.Name))
                throw new JsonException($"Duplicate value property '{property.Name}'.");
            return KeyValuePair.Create(property.Name, read(property.Value));
        }));
    }

    private void WriteValue(Utf8JsonWriter writer, Value value)
    {
        if (preserveTypes)
        {
            writer.WriteStartArray();
            writer.WriteStringValue(value.Kind.ToString());
        }

        switch (value)
        {
            case Value.BooleanValue boolean:
                writer.WriteBooleanValue(boolean.Data);
                break;
            case Value.IntegerValue integer:
                writer.WriteNumberValue(integer.Data);
                break;
            case Value.DecimalValue number:
                writer.WriteNumberValue(number.Data);
                break;
            case Value.StringValue text:
                writer.WriteStringValue(text.Data);
                break;
            case Value.DateTimeValue date:
                writer.WriteStringValue(date.Data.ToString("O", CultureInfo.InvariantCulture));
                break;
            case Value.DurationValue duration:
                writer.WriteStringValue(duration.Data.ToString("c", CultureInfo.InvariantCulture));
                break;
            case Value.ArrayValue array:
                writer.WriteStartArray();
                foreach (Value item in array.Data)
                    WriteValue(writer, item);
                writer.WriteEndArray();
                break;
            case Value.ObjectValue obj:
                writer.WriteStartObject();
                foreach (var (key, item) in obj.Data)
                {
                    writer.WritePropertyName(key);
                    WriteValue(writer, item);
                }
                writer.WriteEndObject();
                break;
            default:
                writer.WriteNullValue();
                break;
        }

        if (preserveTypes)
            writer.WriteEndArray();
    }
}
