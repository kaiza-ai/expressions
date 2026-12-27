using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ValueTests
{
    [Fact]
    public void SnapshotsNestedCollectionsAndSupportsStructuralEquality()
    {
        var customer = new Dictionary<string, object?> { ["name"] = "Sam", ["vip"] = true };
        var customers = new List<object?> { customer, null };
        Value original = Value.From(new Dictionary<string, object?> { ["items"] = customers, ["total"] = 2m });

        customer["name"] = "Lee";
        customers.RemoveAt(1);
        customers.Add(1);

        using var json = JsonDocument.Parse("""{"total":2.0,"items":[{"vip":true,"name":"Sam"},null]}""");
        Value same = Value.From(json.RootElement);
        Assert.Equal(original, same);
        Assert.Equal(original.GetHashCode(), same.GetHashCode());
        Assert.Single(new HashSet<Value> { original, same });
        Assert.NotEqual(original, Value.From(new Dictionary<string, object?> { ["items"] = customers, ["total"] = 2m }));
        Assert.NotEqual<Value>(Value.From(2), Value.From(2m));
        Assert.NotEqual(Value.From(new[] { 1, 2 }), Value.From(new[] { 2, 1 }));
    }

    [Fact]
    public void RejectsUnsupportedAndCyclicClrValues()
    {
        var cycle = new List<object?>();
        cycle.Add(new Dictionary<string, object?> { ["cycle"] = cycle });

        Assert.Contains("Cyclic", Assert.Throws<ArgumentException>(() => Value.From(cycle)).Message);
        Assert.Contains("cannot be converted", Assert.Throws<ArgumentException>(() => Value.From(new { Name = "Sam" })).Message);
        Assert.Throws<ArgumentException>(() => Value.From(new Dictionary<int, string> { [1] = "Sam" }));
        Assert.Throws<ArgumentException>(() => Value.From(new int[2, 2]));
        Assert.Throws<ArgumentNullException>(() => Value.Array([null!]));
    }

    [Fact]
    public void NormalizesNumericTypesAndRejectsOutOfRangeConversions()
    {
        Assert.All(new object[] { (byte)7, (sbyte)7, (ushort)7, (short)7, 7, 7u, 7L, 7UL, (Int128)7 },
            input => Assert.Equal(Value.From(7L), Value.From(input)));
        Assert.Equal(Value.From(7L), Value.From(7u));
        Assert.Equal(new Value.IntegerValue(long.MaxValue), Value.From((ulong)long.MaxValue));
        Assert.Throws<OverflowException>(() => Value.From(ulong.MaxValue));
        Assert.Throws<OverflowException>(() => Value.From((object)ulong.MaxValue));
        Assert.Throws<OverflowException>(() => Value.From(double.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => Value.From(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => Value.From(float.PositiveInfinity));
        Assert.Equal(new Value.DecimalValue(0.1m), Value.From(0.1f));
        Assert.Equal(new Value.DecimalValue(0.1m), Value.From(0.1d));
        Assert.Equal(new Value.DecimalValue(0m), Value.From(double.Epsilon));
    }

    [Fact]
    public void TaggedJsonPreservesKindsPrecisionOffsetsAndDurationTicks()
    {
        const decimal precise = 0.1234567890123456789012345678m;
        var date = new DateTimeOffset(2025, 6, 2, 10, 0, 0, TimeSpan.FromMinutes(330)).AddTicks(7);
        TimeSpan duration = TimeSpan.FromTicks(-123456789);
        Value original = Value.Object(new Dictionary<string, Value>
        {
            ["values"] = Value.Array([Value.Null, Value.True, Value.False, Value.From(long.MinValue), Value.From(1m),
                Value.From(precise), Value.From(date), Value.From(duration), Value.From("2025-06-02"), Value.Object([])]),
            ["Integer"] = Value.Array([Value.From("Decimal"), Value.From(2)])
        });
        var options = new JsonSerializerOptions { Converters = { new ValueJsonConverter(preserveTypes: true) } };

        string json = JsonSerializer.Serialize(original, options);
        var roundTrip = Assert.IsType<Value.ObjectValue>(JsonSerializer.Deserialize<Value>(json, options));
        var values = Assert.IsType<Value.ArrayValue>(roundTrip.Data["values"]).Data;
        Assert.Equal(original, roundTrip);
        Assert.Equal(1m, Assert.IsType<Value.DecimalValue>(values[4]).Data);
        Assert.Equal(precise, Assert.IsType<Value.DecimalValue>(values[5]).Data);
        Assert.True(date.EqualsExact(Assert.IsType<Value.DateTimeValue>(values[6]).Data));
        Assert.Equal(duration.Ticks, Assert.IsType<Value.DurationValue>(values[7]).Data.Ticks);
        Assert.DoesNotContain("Kaiza.Expressions", json);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Value>("""["Integer",1.5]""", options));
    }

    [Fact]
    public void NativeJsonInteroperatesWithoutInferringDatesOrDurations()
    {
        const string json = """{"numbers":[1,1.0,79228162514264337593543950335],"strings":["2025-06-02T00:00:00Z","00:03:00"],"null":null,"bool":false}""";
        var value = Assert.IsType<Value.ObjectValue>(JsonSerializer.Deserialize<Value>(json));
        Assert.Equal(Value.From(JsonNode.Parse(json)), value);
        Assert.Equal(value, JsonSerializer.Deserialize<Value>(JsonSerializer.Serialize<Value>(value)));
        Assert.Same(Value.Null, value.Data["null"]);
        Assert.False(value.Data.ContainsKey("missing"));
        Assert.Same(Value.False, value.Data["bool"]);

        var numbers = Assert.IsType<Value.ArrayValue>(value.Data["numbers"]).Data;
        Assert.IsType<Value.IntegerValue>(numbers[0]);
        Assert.IsType<Value.DecimalValue>(numbers[1]);
        Assert.Equal(Value.From(decimal.MaxValue), numbers[2]);
        Assert.All(Assert.IsType<Value.ArrayValue>(value.Data["strings"]).Data,
            item => Assert.IsType<Value.StringValue>(item));

        Value date = Value.From(new DateTimeOffset(2025, 6, 2, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(Value.From("2025-06-02T00:00:00.0000000+00:00"),
            JsonSerializer.Deserialize<Value>(JsonSerializer.Serialize(date)));
        Assert.Same(Value.Null, JsonSerializer.Deserialize<Value>("null"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Value>("1e100"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Value>("""{"x":1,"x":2}"""));
    }
}
