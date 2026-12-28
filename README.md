# Kaiza Expressions

Kaiza Expressions is a standalone .NET 10 library for evaluating expressions and rendering text templates. Callers supply a context or dictionary of bindings and can register their own functions on an evaluator instance.

## Quick start

Install the package in your .NET 10 project.

~~~sh
dotnet add package Kaiza.Expressions --version 1.0.0
~~~

~~~csharp
using System.Collections.Generic;
using Kaiza.Expressions;

var evaluator = new ExpressionEvaluator();
var templates = new TemplateEngine(evaluator);
var context = new Dictionary<string, Value>
{
    ["name"] = Value.From("Sam"),
    ["val"] = Value.From(4),
    ["order"] = Value.From(new Dictionary<string, object?>
    {
        ["customer"] = new Dictionary<string, string> { ["status"] = "approved" },
        ["items"] = new[] { new Dictionary<string, object?> { ["name"] = "Notebook", ["price"] = 125m } }
    })
};

Value result = evaluator.Evaluate("order.items[0].price > 100 && val < 10", context);
if (result is Value.BooleanValue { Data: true })
    System.Console.WriteLine("Approved");

string message = templates.Evaluate(
    "Hello {{ name }}\n\nYou are number {{ val + 1 }} in the queue", context);
// Hello Sam
//
// You are number 5 in the queue
~~~

## Runtime values

Bindings, evaluated expressions, and function inputs and results use `Value`. The nine kinds are Null, Boolean, Integer (`long`), Decimal (`decimal`), String, DateTime (`DateTimeOffset`), Duration (`TimeSpan`), Array, and Object. Use `Value.Null` for an explicit null. Pattern-match on a subtype, such as `Value.StringValue { Data: var text }`, to retrieve the CLR representation. `Kind` is also available for inspection.

- Use `Value.Array` and `Value.Object` to build collections of values. They expose immutable data, with ordinal string keys for objects. Use `Value.From` at the CLR boundary to snapshot string-keyed dictionaries and finite enumerables recursively. For a generic string-keyed dictionary exposed only through a generic interface, use `Value.FromDictionary`.
- `Value.From` also accepts `JsonElement`, `JsonDocument`, and `JsonNode`. Unsupported CLR types, such as application records and anonymous objects, raise `ArgumentException`. Supply their properties explicitly as a dictionary. Cyclic collections and multidimensional CLR arrays are rejected.
- Integer conversions use the signed 64-bit range and throw `OverflowException` outside it. Finite `Half`, `float`, and `double` use .NET's conversion to `decimal`, which can round or underflow to zero. Non-finite numbers raise `ArgumentOutOfRangeException`. Finite numbers outside the decimal range raise `OverflowException`.
- `DateOnly` becomes midnight UTC. A UTC or unspecified `DateTime` becomes a timestamp at offset zero, and a local `DateTime` uses the local offset. A `DateTimeOffset` retains its offset.
- CLR `Value` equality and hashing are structural and kind-sensitive. Object insertion order does not affect equality. DateTime equality uses the UTC instant. Expression equality additionally compares Integer and Decimal by numeric value, including inside arrays and objects.

### JSON

Serialize with `JsonSerializer.Serialize<Value>(value)` and deserialize with `JsonSerializer.Deserialize<Value>(json)`. The default converter uses JSON objects, arrays, strings, numbers, booleans, and null. A number that can be read as `long` becomes Integer. Other numbers use .NET decimal parsing, which rounds values with excess precision and rejects numbers outside the decimal range. DateTime and Duration write invariant round-trip strings. JSON strings are always read as String values in this mode. A Decimal written as a whole number without a fractional part can come back as Integer. Duplicate object keys raise `JsonException`.

Register the tagged converter on both ends when you need exact kinds, offsets, or duration ticks. It encodes each value as a two-element `[kind, payload]` array, for example `["Decimal",1]`. It tags nested values recursively, including object properties that could otherwise be mistaken for tags.

~~~csharp
using System.Text.Json;

var options = new JsonSerializerOptions
{
    Converters = { new ValueJsonConverter(preserveTypes: true) }
};
string json = JsonSerializer.Serialize<Value>(Value.From(1m), options);
Value restored = JsonSerializer.Deserialize<Value>(json, options)!;
~~~

## Expressions

| Feature | Example |
| --- | --- |
| Context variables and arithmetic | `val + 100` |
| Nested object properties | `order.customer.status == 'approved'` |
| Dictionary indexing with literal or computed string keys | `headers['content-type']` or `headers[key]` |
| Null-safe access and fallback values | `order.customer?.name ?? 'Guest'` |
| Zero-based array indexing | `order.items[val - 4].price` |
| Member and index access on expression results | `first(order.items).name`, `[1, 2][0]`, or `(order.items \| first).price` |
| Comparisons and Boolean logic | `val >= 1 && !(val >= 10)` or `val >= 1 and not (val >= 10)` |
| Conditional expression | `aa > bb ? aa : bb` |
| Date literals and comparisons | `order.dueDate < @'2026-01-01'` |
| Duration literals and arithmetic | `@'2026-01-01T09:30Z' + #'01:30:00'` |
| Direct function calls | `len(substr('abcdef', 1, 5))` |
| Function pipelines | `'abcdef' \| substr(1, 5) \| len` |
| Array literals and aggregates | `sum([1, 2, 3])` or `[1, 2, 3] \| average` |
| Object literals | `{customer: name, "queue number": val + 1}` |

- Whole-number literals use Integer within the signed 64-bit range. Literals with a decimal point or a larger magnitude use Decimal within its range.
- Integer addition, subtraction, multiplication, and negation use checked `long` arithmetic. Mixed arithmetic promotes to `decimal`, and division always returns Decimal. Arithmetic uses .NET decimal precision and rounding, including for non-terminating quotients. Overflow raises `OverflowException`. Division by zero raises `DivideByZeroException`.
- Comparisons use `==`, `!=`, `<`, `<=`, `>`, and `>=`. Equality is structural, uses ordinal string comparison, and treats incompatible kinds as unequal. Ordered comparisons accept two numbers, two dates, or two durations. Ordering incompatible operands and using Null in arithmetic or Boolean operations raise `InvalidOperationException`.
- Boolean operators require Boolean operands. The case-sensitive keywords `and`, `or`, and `not` are aliases for `&&`, `||`, and `!`. Both forms can be mixed in expressions and templates. `and` and `or` short-circuit in either spelling. Member and index access bind before unary operators, unary operators before pipes, pipes before binary arithmetic, and comparisons before `and` and `or`. `and` binds before `or`. Use parentheses to group an expression.
- The lowercase words `and`, `or`, and `not` are reserved as variable, loop variable, and function names. They can still be used as object keys and member names, as in `{and: true}.and`.
- Literals include `true`, `false`, `null`, and single- or double-quoted strings. Strings support backslash escapes for quotes, backslashes, newline, carriage return, and tab.
- Array literals can contain expressions and other arrays. `[]` creates an empty array.
- Object literals use comma-separated `key: expression` pairs in braces. `{}` creates an empty object. Keys can be bare names or quoted strings. Values can be any expression, including nested arrays and objects. Duplicate keys and trailing commas are syntax errors.
- Object keys are case-sensitive. Missing variables and properties raise `KeyNotFoundException`. Array indexes must be whole numbers. Negative or out-of-bounds indexes raise `ArgumentOutOfRangeException`, and other invalid index types raise `InvalidOperationException`.
- Dictionary brackets accept string keys, including keys with spaces, hyphens, or dots. A present key can return `null`. A missing key raises `KeyNotFoundException`.
- Access can follow a literal, a function call, or a parenthesized expression, as in `[1, 2][0]`, `first(order.items)['name']`, and `(order.items | first).price`. Group a pipeline in parentheses to access its result. The same syntax works in templates, for example `{{ first(order.items).name }}`.
- `?.` returns `null` and skips the rest of the access chain when its receiver is `null`. Use it at each hop that may have a null receiver, as in `order?.customer?.name`. Parentheses end a chain, so `(order?.customer)?.name` starts a new null-safe access. A missing member on a non-null receiver still raises `KeyNotFoundException`.
- `??` evaluates the right operand only when the left operand is `null`. Values such as `false`, `0`, and `''` are kept. `??` binds after the other binary operators and pipes, and chains from right to left.
- `condition ? whenTrue : whenFalse` requires a Boolean condition and evaluates only the selected branch. Both branches must be valid expressions, and their values can have different kinds. `? :` binds after `??`, so `flag ?? false ? aa : bb` groups as `(flag ?? false) ? aa : bb`. Nested conditionals group from right to left. The same syntax works in templates, as in `{{ aa > bb ? aa : bb }}`.

### Constructing objects

With the quick-start context, `{customer: name, "queue number": val + 1, flags: [true, null]}` returns an Object with customer `'Sam'`, queue number `5`, and the two flags. You can access properties on the result directly, as in `{ticket: {id: val + 1}}.ticket.id`, which returns `5`.

Property values are evaluated in source order. The resulting object has case-sensitive keys, and its property order is unspecified. For example, the template `{{ {customer: name} }}` renders as `{"customer":"Sam"}`.

### Dates and durations

Use `@'yyyy-MM-dd'` for a date literal at midnight UTC. Timestamps use `T` between the date and time and require either `Z` for UTC or a signed offset in `±HH:mm` form. Hours and minutes are required. Seconds are optional and can have one to seven fractional digits. A literal produces a DateTime value. Use `parseDate` to convert date strings supplied at runtime.

| Expression | Result |
| --- | --- |
| `@'2026-01-01'` | `2026-01-01T00:00:00+00:00` |
| `@'2026-01-01T09:30Z' == @'2026-01-01T15:00:00+05:30'` | `true` |
| `@'2026-01-01T09:30:00+05:30' \| addDuration(#'01:30')` | `2026-01-01T11:00:00+05:30` |

In a template, `{{ @'2026-01-01' | formatDate('yyyy-MM-dd') }}` renders as `2026-01-01`.

Use `#'...'` for a Duration literal. It accepts the same invariant .NET `TimeSpan` text as `parseDuration`, including signed intervals, days, and fractional seconds. Invalid or out-of-range literals are rejected during parsing.

| Expression | Result |
| --- | --- |
| `#'01:30' + #'00:15'` | Duration of 1 hour and 45 minutes |
| `#'-00:01:30' \| totalMinutes` | `-1.5` |
| `@'2026-01-01T09:30Z' + #'01:30:00'` | `2026-01-01T11:00:00+00:00` |

In a template, `{{ #'00:00:01.5' }}` renders as `00:00:01.5000000`.

Dates compare by UTC instant. Durations compare by tick count. Two durations can be added or subtracted, and unary minus negates a duration. Adding a duration to a date or subtracting one from a date preserves the timestamp's offset. Subtracting two dates returns the elapsed duration between their UTC instants. Out-of-range timestamp arithmetic raises `ArgumentOutOfRangeException`, and duration overflow raises `OverflowException`.

### Context access

Create a `Context` for a root scope and call `CreateScope()` to create a child. Children can create further children and see updates to their parent scopes.

~~~csharp
var root = new Context(context);
IContext child = root.CreateScope();
child.Set("val", Value.From(2));
child.SetProperty("order", ["customer", "name"], Value.From("Gordon"));

templates.Evaluate("{{ order.customer.name }} has {{ val }} items", child); // "Gordon has 2 items"
child.Remove("val");
evaluator.Evaluate("val", child); // Integer 4
~~~

Lookup starts in the current scope and follows its parents. `TryResolve` distinguishes a present `Value.Null` binding from a missing name through its Boolean return. A local binding shadows an inherited binding, including when it holds Null. `Set`, `SetProperty`, and `Remove` write only to the current scope. For `SetProperty`, the root binding and intermediate objects must exist. The final property can be new. Updating a path creates a new local binding and shares untouched immutable values.

Call `CommitScope` on the immediate parent to publish a child's local bindings.

~~~csharp
IContext draft = root.CreateScope();
draft.Set("order", Value.From(new Dictionary<string, decimal> { ["total"] = 150m }));
draft.Set("shipping", Value.From(new Dictionary<string, string> { ["method"] = "standard" }));
root.CommitScope(draft);
evaluator.Evaluate("order.total", root); // Decimal 150
evaluator.Evaluate("shipping.method", root); // String "standard"
~~~

`CommitScope` publishes the bindings currently stored in the child in one update. Each matching parent binding is replaced in full. Other parent bindings keep their values. `Remove` drops a local binding from the set to publish. Later child edits are isolated from the committed values. To publish nested changes to the root, commit each child into its immediate parent in turn. Uncommitted scopes can be discarded freely. Coordinate commits to a shared parent with reads and writes as you would for `Set`.

`new Context(values)` snapshots the bindings with ordinal keys. Evaluator and template overloads that accept a dictionary directly use that dictionary's top-level lookup behavior. Coordinate writes to a scope or caller-owned dictionary with concurrent readers. Independent child scopes can be evaluated concurrently while their ancestors are stable.

## Functions

Direct calls pass the input as the first argument. A pipe supplies that input from the previous expression. For functions without additional arguments, `value | len` and `value | len()` are equivalent. Direct calls and pipes can be mixed.

The signatures below show pipe form. For example, `value | round(2)` is equivalent to `round(value, 2)`.

| Group | Functions | Behavior |
| --- | --- | --- |
| String | `len`, `substr(start, length)`, `trim`, `upper`, `lower`, `replace(old, new)`, `contains(value)`, `split(separator)`, `startsWith(prefix)`, `endsWith(suffix)` | Length and zero-based substring positions use UTF-16 code units. Casing is invariant. String matching is case-sensitive and ordinal. |
| Math | `abs`, `round`, `round(places)`, `floor`, `ceil`, `formatNumber(format)` | Arithmetic helpers return decimals. `round` defaults to zero decimal places, accepts 0–28 places, and rounds midpoints to even. `formatNumber` returns a string. |
| Date | `parseDate`, `parseDate(format)`, `formatDate(format)`, `addDays(days)`, `addDuration(duration)` | Parsing and formatting use invariant culture. `parseDate` returns a DateTime value and assumes UTC when the text has no offset. Both addition functions preserve the input offset. |
| Duration | `parseDuration`, `totalDays`, `totalHours`, `totalMinutes`, `totalSeconds` | Parse invariant .NET time interval text or convert a Duration to decimal units. |
| Collection | `count`, `first`, `last`, `sum`, `min`, `max`, `average`, `contains(value)`, `join(separator)` | Accept Array values. `count` also accepts Object values. `min` and `max` also accept one or more numbers, as in `max(100)`, `max(100, 200, 300)`, or `100 \| max(200, 300)`. The numeric aggregates return decimals. On empty arrays, `count` and `sum` return zero, and `first`, `last`, `min`, `max`, and `average` raise `InvalidOperationException`. |
| Object | `get(key)`, `hasKey(key)`, `keys` | Look up case-sensitive string keys or return all keys as an Array of strings in unspecified order. |
| Conversion | `toNumber`, `toString`, `toBoolean` | Explicit conversions to decimal numbers, text, and Booleans. |

### Numeric formatting

`formatNumber(number, format)` takes an Integer or Decimal and a non-empty .NET numeric format string. It uses invariant culture and supports both standard formats and custom patterns. Integer-only formats such as `D` and `X` require an Integer input.

| Expression | Result |
| --- | --- |
| `formatNumber(1234.5, 'N2')` | `'1,234.50'` |
| `42 \| formatNumber('D5')` | `'00042'` |
| `0.125 \| formatNumber('0.0%')` | `'12.5%'` |

The same function works in templates, for example `{{ order.total \| formatNumber('N2') }}`.

### Adding to dates

`addDuration(date, duration)` takes a DateTime and a Duration and returns a DateTime at the original offset. Use a duration literal such as `#'01:30'` for a fixed value or `parseDuration(text)` for text supplied at runtime. It accepts negative and fractional durations. `addDays(date, days)` is a shortcut for signed whole-day counts.

With `start` set to `2025-01-01T23:30:00+05:30`:

| Expression | Result |
| --- | --- |
| `addDuration(start, #'01:30')` | `2025-01-02T01:00:00+05:30` |
| `start \| addDuration(#'-00:15')` | `2025-01-01T23:15:00+05:30` |
| `start \| addDays(1)` | `2025-01-02T23:30:00+05:30` |

### Parsing and converting durations

`parseDuration(text)` uses invariant .NET `TimeSpan` parsing. Common forms include a whole number of days, `hh:mm`, `hh:mm:ss`, and `d.hh:mm:ss`. Seconds can have fractional digits, and a leading minus sign makes the duration negative. Invalid or out-of-range text raises `FormatException`.

| Expression | Result |
| --- | --- |
| `parseDuration('1.02:03:04')` | Duration of 1 day, 2 hours, 3 minutes, and 4 seconds |
| `'-00:30:00' \| parseDuration` | Duration of negative 30 minutes |
| `parseDuration('01:30') + parseDuration('00:15')` | Duration of 1 hour and 45 minutes |

In a template, `{{ '00:00:01.5' | parseDuration }}` renders as `00:00:01.5000000`.

`totalDays`, `totalHours`, `totalMinutes`, and `totalSeconds` each take one Duration and return the full elapsed amount in the requested unit as a Decimal, including fractions and the sign. A day is 24 hours. The functions divide the duration's ticks by the ticks per unit using decimal arithmetic.

| Expression | Result |
| --- | --- |
| `totalDays(parseDuration('1.12:00:00'))` | `1.5` |
| `'1.12:00:00' \| parseDuration \| totalHours` | `36` |
| `totalMinutes(parseDuration('-00:01:30'))` | `-1.5` |
| `'00:01:30.25' \| parseDuration \| totalSeconds` | `90.25` |

### Collection and text helpers

- Array `contains` uses the same equality rules as `==`, including structural equality and numeric equality across Integer and Decimal.
- Object `count` and `keys` include properties whose values are `null`. An empty object has count zero and returns an empty key array.
- `split` matches a non-empty string separator verbatim and preserves empty fields, including leading and trailing ones. Empty input yields one empty field.
- `join` takes an Array of strings and a string separator. It preserves empty fields and returns an empty string for an empty array. The separator may be empty.
- `startsWith` and `endsWith` return `true` for an empty prefix or suffix.

| Expression | Result |
| --- | --- |
| `contains([1, 2], 2.0)` | `true` |
| `count(order)` | `2` for the order in the quick start |
| `order \| keys \| contains('items')` | `true` |
| `split('a::b::', '::')` | `['a', 'b', '']` |
| `['a', 'b'] \| join(', ')` | `'a, b'` |
| `startsWith('report.csv', 'report')` | `true` |
| `'report.csv' \| endsWith('.CSV')` | `false` |

### Optional object lookups

`get(object, key)` returns the stored value or `null` if the key is missing. `hasKey(object, key)` returns `true` for any present key, including one whose value is `null`. Both functions require an Object and a String key.

For a `headers` object with `content-type` set to `'application/json'`, `etag` set to `null`, and no `accept` key:

| Expression | Result |
| --- | --- |
| `get(headers, 'content-type')` | `'application/json'` |
| `(headers \| get('accept')) ?? 'text/plain'` | `'text/plain'` |
| `headers \| get('etag')` | `null` |
| `hasKey(headers, 'accept')` | `false` |
| `headers \| hasKey('etag')` | `true` |

### Type conversions

- `toNumber` returns a decimal from a numeric value, a Boolean (`true` becomes `1`, `false` becomes `0`), or invariant numeric text. Text accepts signs, decimal points, and exponents. Use `.` as the decimal separator. For example, `toNumber('12.50') + 1` returns `13.50`.
- `toString` uses invariant formatting, like template substitutions. `null | toString` returns an empty string, and `toString(true)` returns `True`.
- `toBoolean` accepts Booleans, finite numbers, and `true` or `false` text with optional surrounding whitespace and any casing. Zero becomes `false`, and other numbers become `true`. For example, `' TRUE ' | toBoolean` returns `true`.
- Each conversion takes one input. Unparseable text raises `FormatException`, unsupported input types raise `InvalidOperationException`, and values outside the decimal range raise `OverflowException` in `toNumber`.

### Custom functions

`RegisterFunction` associates a case-sensitive name with an `ExpressionFunction` delegate on one evaluator instance. The delegate receives a `Value` input and an `IReadOnlyList<Value>` of evaluated additional arguments in order. It returns a `Value`. Function names must be valid expression identifiers. Duplicate registrations raise `ArgumentException`.

If your application registered a custom `keys`, `split`, `join`, `startsWith`, or `endsWith` function, rename the registration and update the expressions that call it. These names are now used by built-ins.

~~~csharp
ExpressionFunction greet = (input, arguments) =>
    Value.From($"{((Value.StringValue)arguments[0]).Data} {((Value.StringValue)input).Data}");
evaluator.RegisterFunction("greet", greet);

evaluator.Evaluate("name | greet('Hello')", context); // "Hello Sam"
evaluator.Evaluate("greet(name, 'Hello')", context);  // "Hello Sam"
~~~

## Templates

`TemplateEngine` provides the template APIs `Validate`, `Parse`, and `Evaluate` in the same assembly as `ExpressionEvaluator`. Construct it with an evaluator to use that instance's registered functions and resource limits.

`TemplateEngine.Evaluate` returns a string. It evaluates `{{ expression }}` placeholders with the supplied context. Surrounding text and whitespace are preserved by default. Results share the invariant formatting used by `toString`. Null renders as empty text, Booleans as `True` or `False`, numbers with invariant decimal formatting, and strings as supplied. Dates use the invariant `DateTimeOffset` display with the offset, and durations use the `c` format. Arrays and objects render as compact native JSON, with round-trip date strings inside collections. Object property order is unspecified.

~~~text
{% if order.customer.status == 'approved' %}
Approved for {{ name }}.
{% elif val < 10 %}
You are number {{ val + 1 }} in the queue.
{% else %}
Please wait.
{% endif %}

{% for item in order.items %}
{{ loop.index }}. {{ item.name }}{% if loop.last %} (last){% endif %}
{% else %}
No items.
{% endfor %}
~~~

- `if` and `elif` conditions must return Booleans. The first matching branch renders. Later conditions and skipped branches are never evaluated.
- `for` accepts an Array or Object. Object entries expose `Key` and `Value`. The collection expression runs once, and an optional `else` renders in the enclosing scope when there are no items.
- Loops and conditionals can nest. The item variable is scoped to the loop body. `loop.index` starts at one, and `loop.first` and `loop.last` identify the boundaries of the innermost loop. The name `loop` is reserved as a loop variable.

### Comments

`{# ... #}` adds a comment. Comment content can span lines and is ignored during validation and rendering. The first `#}` closes the comment.

### Raw blocks

`{% raw %}` emits its contents as literal text through the first `{% endraw %}` tag. Use a raw block to show template examples or to emit text containing another language's delimiters. For example, `{% raw %}Hello {{ name }}{% endraw %}` renders as `Hello {{ name }}`.

### Whitespace trimming

Put `~` immediately after an opening delimiter to trim whitespace before the tag, or immediately before a closing delimiter to trim whitespace after it. The markers can be used independently on placeholders, directives, and comments. Trimming removes contiguous source whitespace, including line breaks, and stops at the next tag or non-whitespace character. Spaces inside a substituted value are preserved.

~~~text
A
  {{~ 'B' ~}}
  {#~ this comment produces no output ~#}
C
~~~

This renders `ABC`. Raw block tags also accept trim markers. For example, `{% raw ~%} {{ name }} {%~ endraw %}` trims the edges of the raw content and renders `{{ name }}`.

## Validate before running

Use `ExpressionEvaluator.Validate(source)` and `TemplateEngine.Validate(source)` to check syntax without supplying a context or running functions. Both return a list of diagnostics. An empty list means the source passed validation.

~~~csharp
foreach (var diagnostic in templates.Validate("Hello {{ name + }}"))
{
    System.Console.WriteLine($"{diagnostic.Line}:{diagnostic.Column} {diagnostic.Message}");
}
~~~

A diagnostic includes a message, one-based line and column, and a source span with zero-based `Start` and `Length`. Columns and spans count UTF-16 code units. A zero-length span marks an insertion point, such as where an operand is missing. Template locations refer to the full template source.

Template validation checks expressions in every branch and reports errors in independent expressions. It stops at the first malformed block or tag. Validation checks syntax and the configured input limit. Names, function arguments, and result types are checked at evaluation time. Both methods accept an optional cancellation token.

## Parse once, evaluate repeatedly

Use `Parse` on either `ExpressionEvaluator` or `TemplateEngine` to prepare reusable syntax. Pass the result and a context to the corresponding `Evaluate` overload.

~~~csharp
ParsedExpression nextNumber = evaluator.Parse("val + 1");
ParsedTemplate greeting = templates.Parse("Hello {{ name }}");

evaluator.Evaluate(nextNumber, context); // Integer 5
evaluator.Evaluate(nextNumber, new Dictionary<string, Value> { ["val"] = Value.From(9) }); // Integer 10
templates.Evaluate(greeting, context); // "Hello Sam"
templates.Evaluate(greeting, new Dictionary<string, Value> { ["name"] = Value.From("Lee") }); // "Hello Lee"
~~~

Parsing captures syntax only. The evaluator used for each run supplies the function registry and limits. Each render tracks its own loop iterations and output length. Parsing and evaluation both accept optional cancellation tokens. A parsed template checks syntax in every embedded expression up front, including branches a particular render may skip. Use `TemplateEngine.Validate` or `ExpressionEvaluator.Validate` when you want structured diagnostics.

## Evaluation limits and cancellation

| Limit | Default | What it counts |
| --- | ---: | --- |
| `MaxInputLength` | 65,536 | Expression or template source length in UTF-16 code units. |
| `MaxLoopIterations` | 10,000 | Total iterations across all loops in one render. |
| `MaxTemplateOutputLength` | 1,048,576 | Rendered UTF-16 code units, including literal text and substitutions. |

Set limits when constructing an evaluator. A limit of zero permits zero units of that resource. Exceeding a limit throws `EvaluationLimitExceededException`, which exposes `LimitName` and `Limit`.

~~~csharp
using var cancellation = new System.Threading.CancellationTokenSource(System.TimeSpan.FromSeconds(2));
var limited = new ExpressionEvaluator(new EvaluationLimits
{
    MaxInputLength = 8_192,
    MaxLoopIterations = 500,
    MaxTemplateOutputLength = 32_768
});

var limitedTemplates = new TemplateEngine(limited);
string output = limitedTemplates.Evaluate("Hello {{ name }}", context, cancellation.Token);
Value value = limited.Evaluate("val + 1", context, cancellation.Token);
~~~

Cancellation is cooperative and throws `OperationCanceledException`. The evaluator checks the token before and after built-in and custom function calls. CLR collection snapshots are taken before evaluation.

## Build and test

Run from the repository root with the .NET 10 SDK.

~~~sh
dotnet build src/Kaiza.Expressions.slnx
dotnet test src/Kaiza.Expressions.slnx
~~~

The solution contains the [expression library](src/Kaiza.Expressions/) and its [xUnit tests](src/Kaiza.Expressions.Tests/).

## Publishing a release

Configure a [NuGet Trusted Publishing policy](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing#github-actions-setup) for `kaiza-ai/expressions` and `publish-nuget.yml`. Leave the environment blank and scope publishing to `Kaiza.Expressions`, including permission to push a new package for the first release. Set the `NUGET_USER` GitHub Actions secret to the NuGet.org profile username associated with the policy.

Set `Version` in the library project and update the install command above. After merging the release changes, push a tag matching the version with a leading `v`. Use `vX.Y.Z` for stable releases or `vX.Y.Z-preview.N` for prereleases. GitHub Actions builds, tests, packs, and publishes the package to NuGet.org.

## License

[Apache License 2.0](LICENSE)
