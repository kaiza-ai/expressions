# Kaiza Expressions

Kaiza Expressions is a standalone .NET 10 library for evaluating expressions and rendering text templates. You supply the variables and can register application functions on the evaluator.

## Quick start

~~~sh
dotnet add package Kaiza.Expressions --version 1.0.0
~~~

~~~csharp
using System;
using Kaiza.Expressions;

var evaluator = new ExpressionEvaluator();
var templates = new TemplateEngine(evaluator);
var context = new Context();
context.Set("customer", Value.From("Sam"));
context.Set("order", Value.Object([
    new("total", Value.From(125.5m)),
    new("items", Value.Array([Value.From("Notebook"), Value.From("Pen")]))
]));

Value result = evaluator.Evaluate("order.total >= 100 and count(order.items) > 0", context);
if (result is Value.BooleanValue { Data: true })
    Console.WriteLine("Order qualifies");

string message = templates.Evaluate(
    "Hello {{ customer }}. Your total is {{ order.total | formatNumber('N2') }}.", context);
Console.WriteLine(message); // Hello Sam. Your total is 125.50.
~~~

Both `Evaluate` methods also accept an `IReadOnlyDictionary<string, Value>` directly, including a `Dictionary<string, Value>`.

## Expression syntax

| Feature | Example |
| --- | --- |
| Arithmetic | `(order.total + 5) / 2` |
| Object access | `order.total`, `headers['content-type']`, `headers[key]` |
| Zero-based array access | `order.items[0]`, `['Notebook', 'Pen'][1]` |
| Null-safe member access and fallback | `account?.owner?.name ?? 'Guest'` |
| Comparison and Boolean logic | `order.total >= 100 and not cancelled` |
| Conditional | `order.total >= 100 ? 'Free shipping' : 'Standard shipping'` |
| Function call | `first(order.items)` |
| Collection literals | `[1, 2, 3]`, `{name: customer, "order total": order.total}` |
| Date and duration literals | `@'2026-01-01T09:30Z' + #'01:30:00'` |

- Strings use single or double quotes and support backslash escapes for quotes, backslashes, newline, carriage return, and tab. Identifiers start with a letter or underscore and may also contain digits. The lowercase words `true`, `false`, `null`, `and`, `or`, and `not` are reserved, and can be used as object keys or member names. Collection literals support empty collections. Trailing commas and duplicate object keys are syntax errors.
- Whole-number literals use signed 64-bit Integer when in range. Literals with a decimal point or larger magnitude use Decimal within its range. Integer arithmetic is checked. Mixed numeric arithmetic and division return Decimal.
- Equality (`==`, `!=`) is structural and compares Integer and Decimal by numeric value, including inside collections. String equality is ordinal. Ordered comparisons (`<`, `<=`, `>`, `>=`) accept pairs of numbers, dates, or durations.
- Boolean operators and conditional tests require Boolean values. `and` and `or` short-circuit, and a conditional evaluates only the selected branch. `??` evaluates its fallback only for Null, so values such as `false`, `0`, and `''` are kept.
- Object keys are case-sensitive. Missing variables and keys raise `KeyNotFoundException`. Use `get(object, key)` for an optional key on an existing object. `?.` skips the rest of the access chain when its receiver is Null. Use it at each hop that can have a Null receiver, as in `account?.owner?.name`. Parentheses end the chain. Array indexes must be whole numbers in range.

Operators bind in this order, from tightest to loosest.

1. Member and index access (`.`, `?.`, `[]`)
2. Unary operators (`+`, `-`, `!` or `not`)
3. Pipes (`|`)
4. Multiplication and division (`*`, `/`), then addition and subtraction (`+`, `-`)
5. Ordered comparisons, then equality
6. Boolean AND (`&&` or `and`), then Boolean OR (`||` or `or`)
7. Null coalescing (`??`), then conditional (`? :`), each grouping right to left

Use parentheses to control grouping. For example, `(order.total + 5) | round(2)` rounds the sum, and `([{total: 125.5}] | first).total` accesses a property on the pipeline result.

### Dates and durations

A date literal such as `@'2026-01-01'` means midnight UTC. Timestamps use `T`, hours and minutes, and either `Z` or a signed offset such as `+05:30`. Seconds are optional and can have up to seven fractional digits. Dates compare by UTC instant.

Duration literals use invariant .NET `TimeSpan` text, such as `#'01:30'`, `#'-00:15:00'`, or `#'1.02:03:04.5'`. You can add or subtract durations. Adding a duration to a date or subtracting a duration from a date preserves the offset. Subtracting two dates gives the elapsed Duration. Use `parseDate` and `parseDuration` for strings supplied at runtime.

## Built-in functions

A pipe supplies the first argument, so `order.total | round(2)` is equivalent to `round(order.total, 2)`. Pipes chain left to right. With no additional arguments, `order.items | count` and `order.items | count()` are equivalent. A direct call always needs a first argument.

The table lists functions in pipe form. Square brackets indicate an optional argument.

| Input | Functions | Behavior |
| --- | --- | --- |
| String | `len`, `substr(start, length)`, `trim`, `upper`, `lower`, `replace(old, new)`, `contains(value)`, `startsWith(prefix)`, `endsWith(suffix)`, `split(separator)` | Length and zero-based substring positions count UTF-16 code units. Casing is invariant and matching is ordinal and case-sensitive. `split` requires a non-empty separator and keeps empty fields. |
| Number | `abs`, `round([places])`, `floor`, `ceil`, `formatNumber(format)` | Numeric results are Decimal. `round` defaults to zero places, accepts 0–28, and rounds ties to even. `formatNumber` returns text using an invariant .NET format, such as `'N2'` or `'0.0%'`. Integer-only formats such as `'D5'` require an Integer. |
| Date text | `parseDate([format])` | Parses using invariant culture and assumes UTC when the text has no offset. The optional format requires an exact match. |
| DateTime | `formatDate(format)`, `addDays(days)`, `addDuration(duration)` | Formats using invariant culture. `addDays` takes signed whole days. Both addition functions preserve the offset. |
| Duration text | `parseDuration` | Parses invariant .NET `TimeSpan` text. |
| Duration | `totalDays`, `totalHours`, `totalMinutes`, `totalSeconds` | Returns the full signed elapsed amount in decimal units, including fractions. |
| Array | `count`, `first`, `last`, `sum`, `min`, `max`, `average`, `contains(value)`, `join(separator)` | Aggregates take numeric items and return Decimal. Empty arrays yield zero for `count` and `sum`. `first`, `last`, `min`, `max`, and `average` require items. `contains` uses expression equality. `join` requires string items. |
| Object | `count`, `get(key)`, `hasKey(key)`, `keys` | `get` returns Null for a missing key. `hasKey` checks presence even for a Null value. `count` and `keys` include Null-valued properties. Key order is unspecified. |

`min` and `max` also accept one or more individual numbers, as in `max(100, 200, 300)`.

| Conversion | Accepted input and result |
| --- | --- |
| `toNumber` | Converts numbers, Booleans (1 or 0), and invariant numeric text to Decimal. Numeric text may include an exponent, as in `toNumber('1.2e2')`. |
| `toBoolean` | Accepts Booleans, numbers (zero is false), and `true` or `false` text with optional whitespace and any casing. |
| `toString` | Formats any value using the same rules as a template substitution. |

### Custom functions

Register a case-sensitive identifier on an evaluator. A function receives the first input and the evaluated additional arguments in order. Return `Value.Null` for an explicit Null result. Built-in names are already registered.

~~~csharp
evaluator.RegisterFunction("greet", (input, arguments) =>
{
    if (input is not Value.StringValue name || arguments.Count != 0)
        throw new ArgumentException("greet expects one string.");

    return Value.From($"Hello {name.Data}");
});

evaluator.Evaluate("greet(customer)", context); // String "Hello Sam"
templates.Evaluate("{{ customer | greet }}", context); // "Hello Sam"
~~~

## Templates

`TemplateEngine` shares its evaluator's functions and limits. It evaluates `{{ expression }}` placeholders and preserves surrounding text and whitespace by default.

~~~text
{% if order.total >= 100 %}
Free shipping for {{ customer }}.
{% elif order.total > 0 %}
Standard shipping.
{% else %}
No shipment.
{% endif %}

{% for item in order.items %}
{{ loop.index }}. {{ item }}{% if loop.last %} (last){% endif %}
{% else %}
No items.
{% endfor %}
~~~

- `if` and `elif` require Boolean results. Only the first matching branch renders, and subsequent conditions are skipped.
- `for` evaluates its collection once. It accepts an Array or an Object. Object entries expose `Key` and `Value` and have unspecified order. The optional `else` runs in the enclosing scope for an empty collection.
- Blocks can nest. Each item variable is scoped to its loop body. `loop.index` (one-based), `loop.first`, and `loop.last` refer to the innermost active loop. The name `loop` is reserved as a loop variable.
- `{# comment #}` emits nothing. `{% raw %}Hello {{ customer }}{% endraw %}` emits the literal text `Hello {{ customer }}`.
- Put `~` immediately after an opening delimiter to trim preceding source whitespace, or before a closing delimiter to trim following source whitespace. This applies to placeholders, directives (including raw blocks), and comments. For example, `A {{~ 'B' ~}} C` renders as `ABC`.

Substitutions use invariant formatting. Null renders as empty text, Booleans as `True` or `False`, DateTime with its offset, and Duration in the .NET `c` format. Arrays and objects render as compact JSON. String substitutions are inserted verbatim. Apply escaping for the destination format in your application when needed.

## Values and contexts

Both engines accept an `IReadOnlyDictionary<string, Value>` or an `IReadOnlyContext`. Expressions return a `Value`, with nine kinds: Null, Boolean, Integer (`long`), Decimal (`decimal`), String, DateTime (`DateTimeOffset`), Duration (`TimeSpan`), Array, and Object. Inspect `Kind` or pattern-match on a subtype and read its `Data`.

Use `Value.From` to convert supported CLR scalars, JSON values (`JsonElement`, `JsonDocument`, and `JsonNode`), string-keyed dictionaries, and finite sequences. Collections are copied recursively into immutable values. Use `Value.FromDictionary` for string-keyed sequences of `KeyValuePair<string, T>`, including dictionaries that implement only generic interfaces. Supply the properties of records and other application objects explicitly. Use `Value.Array` and `Value.Object` for collections of existing values and `Value.Null` for an explicit null. CLR `Value` equality is structural and kind-sensitive.

### Scoped bindings

A `Context` snapshots initial bindings with ordinal keys. Use `CreateScope` to inherit bindings and override them locally.

~~~csharp
IContext draft = context.CreateScope();
draft.SetProperty("order", ["total"], Value.From(150m));
evaluator.Evaluate("order.total", context); // Decimal 125.5
evaluator.Evaluate("order.total", draft);   // Decimal 150

context.CommitScope(draft);
evaluator.Evaluate("order.total", context); // Decimal 150
~~~

`Set`, `SetProperty`, and `Remove` affect the current scope. Removing an override exposes any inherited binding. `SetProperty` requires an existing root binding and any intermediate objects. The final key may be new. `CommitScope` publishes the child's current local bindings to its immediate parent, replacing each matching binding in full. `TryResolve` returns true for a present binding whose value is `Value.Null`.

Direct dictionary overloads use the caller's top-level key comparer. Coordinate writes to a context or caller-owned dictionary with concurrent readers.

### JSON round-tripping

`JsonSerializer.Serialize<Value>(value)` and `JsonSerializer.Deserialize<Value>(json)` use ordinary JSON by default. DateTime and Duration serialize as strings and come back as String values. JSON numbers that fit `long` and are written as integers come back as Integer, so a Decimal can change kind.

Register `new ValueJsonConverter(preserveTypes: true)` in the serializer options for both reading and writing to preserve value kinds, date offsets, and duration ticks. This mode tags each value, including nested values, as a `[kind, payload]` pair such as `["Decimal",1]`.

## Validation and reuse

Both engines expose `Validate`, `Parse`, and `Evaluate`. Use `Validate` for syntax diagnostics and input-length checks before evaluation. An empty list means validation passed. Each diagnostic has a message, one-based line and column, and a zero-based span in UTF-16 code units. Template locations refer to the full source. Name lookup, function arguments, and result types are checked at runtime.

Call `Parse` once to reuse syntax with different bindings. The evaluator used for each run supplies the function registry and limits.

~~~csharp
ParsedExpression itemCount = evaluator.Parse("count(order.items)");
ParsedTemplate greeting = templates.Parse("Hello {{ customer }}");

evaluator.Evaluate(itemCount, context); // Integer 2
templates.Evaluate(greeting, context); // "Hello Sam"
var otherContext = new Context();
otherContext.Set("customer", Value.From("Lee"));
templates.Evaluate(greeting, otherContext); // "Hello Lee"
~~~

Both `TemplateEngine.Parse` and `Validate` check expressions in every branch. When you pass template text directly to `Evaluate`, it checks the block structure up front and parses embedded expressions as rendering reaches them. Invalid syntax raises `FormatException` during parsing or when encountered during evaluation.

## Limits and cancellation

Pass an `EvaluationLimits` instance to the `ExpressionEvaluator` constructor to override the defaults.

| Setting | Default | Applies to |
| --- | ---: | --- |
| `MaxInputLength` | 65,536 | Source length in UTF-16 code units, including when evaluating parsed syntax. |
| `MaxLoopIterations` | 10,000 | Total loop iterations per render, across all loops. |
| `MaxTemplateOutputLength` | 1,048,576 | Rendered UTF-16 code units, including literal text and substitutions. |

`Parse` and `Evaluate` throw `EvaluationLimitExceededException` if a limit is exceeded. The exception exposes `LimitName` and `Limit`. `Validate` reports an oversized source as a diagnostic. These APIs accept a `CancellationToken`. Cancellation is cooperative, with checks before and after function calls.

## Build and test

Run from the repository root with the .NET 10 SDK.

~~~sh
dotnet build src/Kaiza.Expressions.slnx
dotnet test src/Kaiza.Expressions.slnx
~~~

## License

[Apache License 2.0](https://github.com/kaiza-ai/expressions/blob/main/LICENSE)
