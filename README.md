# Kaiza Expressions

Kaiza Expressions is a standalone .NET 10 library for evaluating expressions and rendering text templates. Callers supply a context or dictionary of bindings and can register their own functions on an evaluator instance.

## Quick start

Reference the [library project](src/Kaiza.Expressions/Kaiza.Expressions.csproj) from your .NET project.

~~~csharp
using System.Collections.Generic;
using Kaiza.Expressions;

var evaluator = new ExpressionEvaluator();
var templates = new TemplateEngine(evaluator);
var context = new Dictionary<string, object?>
{
    ["name"] = "Sam",
    ["val"] = 4,
    ["order"] = new
    {
        customer = new { status = "approved" },
        items = new[] { new { name = "Notebook", price = 125m } }
    }
};

object? result = evaluator.Evaluate("order.items[0].price > 100 && val < 10", context);
// true

string message = templates.Evaluate(
    "Hello {{ name }}\n\nYou are number {{ val + 1 }} in the queue", context);
// Hello Sam
//
// You are number 5 in the queue
~~~

## Expressions

| Feature | Example |
| --- | --- |
| Context variables and arithmetic | `val + 100` |
| Nested dictionary keys and public readable C# properties | `order.customer.status == 'approved'` |
| Dictionary indexing with literal or computed string keys | `headers['content-type']` or `headers[key]` |
| Null-safe access and fallback values | `order.customer?.name ?? 'Guest'` |
| Zero-based indexing of one-dimensional arrays and `IList` values | `order.items[val - 4].price` |
| Comparisons and Boolean logic | `val >= 1 && !(val >= 10)` |
| Date comparisons | `order.dueDate < cutoff` |
| Direct function calls | `len(substr('abcdef', 1, 5))` |
| Function pipelines | `'abcdef' \| substr(1, 5) \| len` |
| Array literals and aggregates | `sum([1, 2, 3])` or `[1, 2, 3] \| average` |

- Numeric literals and arithmetic results are decimals. Supported arithmetic operators are binary `+`, `-`, `*`, and `/`, plus unary `+` and `-`.
- Comparisons use `==`, `!=`, `<`, `<=`, `>`, and `>=`. Ordered comparisons support numbers and compatible date values. String equality is case-sensitive.
- Boolean operators require Boolean operands. `&&` and `||` short-circuit. Unary operators bind before pipes, pipes before binary arithmetic, and comparisons before `&&` and `||`. Use parentheses to group an expression.
- Literals include `true`, `false`, `null`, and single- or double-quoted strings. Strings support backslash escapes for quotes, backslashes, newline, carriage return, and tab.
- Array literals can contain expressions and other arrays. `[]` creates an empty array.
- C# property names are case-sensitive. Dictionary keys follow the dictionary's comparer. Unknown names raise `KeyNotFoundException`.
- Dictionary brackets accept string keys, including keys with spaces, hyphens, or dots. A present key can return `null`. A missing key raises `KeyNotFoundException`.
- `?.` returns `null` and skips the rest of the context path when its receiver is `null`. Use it at each hop that may have a null receiver, as in `order?.customer?.name`. A missing member on a non-null receiver still raises `KeyNotFoundException`.
- `??` evaluates the right operand only when the left operand is `null`. Values such as `false`, `0`, and `''` are kept. `??` binds after the other binary operators and pipes, and chains from right to left.

### Comparing dates

All six comparison operators support `DateOnly`, `DateTime`, and `DateTimeOffset` values.

- `DateOnly` compares calendar dates. Compare two `DateOnly` values to make a date-only comparison.
- Two `DateTime` values compare by their date and time ticks, regardless of `Kind`. Supply them in the same time zone.
- Two `DateTimeOffset` values compare by UTC instant. A `DateTime` with `Kind` set to `Utc` can also compare with a `DateTimeOffset`. For example, `order.dueDate < parseDate('2026-01-01T00:00:00Z')` works when `dueDate` is a UTC timestamp.
- Ordered comparisons of incompatible values raise `InvalidOperationException`. Equality treats different date types as unequal except for the supported UTC timestamp pairing. Use `parseDate` explicitly to compare a timestamp with date text.

### Context access

The caller chooses which values to expose through the context passed to `ExpressionEvaluator.Evaluate` or `TemplateEngine.Evaluate`. Expressions can read the keys of supplied dictionaries and the public readable instance properties of supplied objects, including those reached through nested values. To expose only selected properties of an object, pass a dictionary or a separate object containing just those values.

Create a `Context` for a root scope and call `CreateScope()` to create a child. Children can create further children and see updates to their parent scopes.

```csharp
var root = new Context();
root.Set("name", "Sam");
root.Set("count", 1);

IContext child = root.CreateScope();
child.Set("count", 2);

evaluator.Evaluate("name | upper", child); // "SAM"
templates.Evaluate("{{ name }} has {{ count }} items", child); // "Sam has 2 items"

child.Remove("count");
evaluator.Evaluate("count", child); // 1
```

Evaluation accepts `IReadOnlyContext`, which exposes `TryResolve`. `IContext` adds `Set`, `Remove`, and `CreateScope`. Lookup starts in the current scope and walks up the parent chain. A local binding shadows an inherited binding even when its value is `null`. `Set` and `Remove` affect only local bindings. Once the top-level identifier resolves, the rest of the path is evaluated on that value. An unknown identifier or missing member still raises `KeyNotFoundException`.

`new Context(values)` creates a shallow copy of an `IReadOnlyDictionary<string, object?>` with case-sensitive ordinal keys. Existing dictionary overloads use the supplied dictionary's lookup behavior through a read-only root context. If an untyped `null` argument makes an overload ambiguous, use a typed argument to select the intended overload.

Independent children of a stable parent can be evaluated concurrently. Coordinate any write to a scope with reads and writes of that scope, including lookups from descendants. Read-only context access does not make stored objects deeply immutable. Callers are responsible for safe access to shared objects, dictionaries passed directly to evaluation, and custom function state during concurrent evaluation.

## Functions

Direct calls pass the input as the first argument. A pipe supplies that input from the previous expression. For functions without additional arguments, `value | len` and `value | len()` are equivalent. Direct calls and pipes can be mixed.

The signatures below show pipe form. For example, `value | round(2)` is equivalent to `round(value, 2)`.

| Group | Functions | Behavior |
| --- | --- | --- |
| String | `len`, `substr(start, length)`, `trim`, `upper`, `lower`, `replace(old, new)`, `contains(value)` | Length and substring positions use UTF-16 code units. Substring positions are zero-based. Casing is invariant, and replacement and containment use case-sensitive ordinal matching. |
| Math | `abs`, `round`, `round(places)`, `floor`, `ceil` | Results are decimals. `round` defaults to zero decimal places, accepts 0–28 places, and rounds midpoints to even. |
| Date | `parseDate`, `parseDate(format)`, `formatDate(format)`, `addDays(days)` | Parsing and formatting use invariant culture. `parseDate` returns a `DateTimeOffset` and assumes UTC when the text has no offset. `formatDate` and `addDays` accept `DateOnly`, `DateTime`, or `DateTimeOffset`. `addDays` accepts signed whole days and preserves the input type. |
| Collection | `count`, `first`, `last`, `sum`, `min`, `max`, `average` | Accept one-dimensional arrays and `IList` values. The numeric aggregates return decimals. On empty collections, `count` and `sum` return zero. The other functions raise `InvalidOperationException`. |
| Conversion | `toNumber`, `toString`, `toBoolean` | Explicit conversions to decimal numbers, text, and Booleans. |

### Type conversions

- `toNumber` returns a decimal from a numeric value, a Boolean (`true` becomes `1`, `false` becomes `0`), or invariant numeric text. Text accepts signs, decimal points, and exponents. Use `.` as the decimal separator. For example, `toNumber('12.50') + 1` returns `13.50`.
- `toString` uses invariant formatting, like template substitutions. `null | toString` returns an empty string, and `toString(true)` returns `True`.
- `toBoolean` accepts Booleans, finite numbers, and `true` or `false` text with optional surrounding whitespace and any casing. Zero becomes `false`, and other numbers become `true`. For example, `' TRUE ' | toBoolean` returns `true`.
- Each conversion takes one input. Unparseable text raises `FormatException`, unsupported input types raise `InvalidOperationException`, and values outside the decimal range raise `OverflowException` in `toNumber`.

### Custom functions

`RegisterFunction` associates a case-sensitive name with an `ExpressionFunction` delegate on one evaluator instance. The delegate receives the input and the evaluated additional arguments in order. Function names must be valid expression identifiers. Duplicate registrations raise `ArgumentException`.

~~~csharp
ExpressionFunction greet = (input, arguments) => $"{arguments[0]} {input}";
evaluator.RegisterFunction("greet", greet);

evaluator.Evaluate("name | greet('Hello')", context); // "Hello Sam"
evaluator.Evaluate("greet(name, 'Hello')", context);  // "Hello Sam"
~~~

## Templates

`TemplateEngine` provides the template APIs `Validate`, `Parse`, and `Evaluate` in the same assembly as `ExpressionEvaluator`. Construct it with an evaluator to use that instance's registered functions and resource limits. Each render shares one evaluation budget across template nodes, loops, and embedded expressions.

`TemplateEngine.Evaluate` returns a string. It evaluates `{{ expression }}` placeholders with the supplied context. Surrounding text and whitespace are preserved. Results use invariant formatting, and `null` renders as empty text.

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
- `for` accepts a non-string enumerable. The collection expression runs once, and an optional `else` renders in the enclosing scope when there are no items.
- Loops and conditionals can nest. The item variable is scoped to the loop body. `loop.index` starts at one, and `loop.first` and `loop.last` identify the boundaries of the innermost loop. The name `loop` is reserved as a loop variable.

### Comments

`{# ... #}` adds a comment. Comment content can span lines and is ignored during validation and rendering. The first `#}` closes the comment. Surrounding whitespace is preserved.

## Validate before running

Use `ExpressionEvaluator.ValidateExpression(source)` and `TemplateEngine.Validate(source)` to check syntax without supplying a context or running functions. Both return a list of diagnostics. An empty list means the source passed validation.

~~~csharp
foreach (var diagnostic in templates.Validate("Hello {{ name + }}"))
{
    System.Console.WriteLine($"{diagnostic.Line}:{diagnostic.Column} {diagnostic.Message}");
}
~~~

A diagnostic includes a message, one-based line and column, and a source span with zero-based `Start` and `Length`. Columns and spans count UTF-16 code units. A zero-length span marks an insertion point, such as where an operand is missing. Template locations refer to the full template source.

Template validation checks expressions in every branch and reports errors in independent expressions. It stops at the first malformed block or tag. Validation checks syntax and the configured input limit. Names, function arguments, and result types are checked at evaluation time. Both methods accept an optional cancellation token.

## Parse once, evaluate repeatedly

Use `ParseExpression` on the evaluator or `Parse` on the template engine to prepare reusable syntax. Pass the result and a context to `ExpressionEvaluator.EvaluateParsedExpression` or `TemplateEngine.Evaluate`.

~~~csharp
ParsedExpression nextNumber = evaluator.ParseExpression("val + 1");
ParsedTemplate greeting = templates.Parse("Hello {{ name }}");

evaluator.EvaluateParsedExpression(nextNumber, context); // 5m
evaluator.EvaluateParsedExpression(nextNumber, new Dictionary<string, object?> { ["val"] = 9 }); // 10m
templates.Evaluate(greeting, context); // "Hello Sam"
templates.Evaluate(greeting, new Dictionary<string, object?> { ["name"] = "Lee" }); // "Hello Lee"
~~~

Parsing captures syntax only. The evaluator used for each run supplies the function registry and limits, and each run gets a fresh budget and template scope. Parsing and evaluation both accept optional cancellation tokens. A parsed template checks syntax in every embedded expression up front, including branches a particular render may skip. Use `TemplateEngine.Validate` or `ExpressionEvaluator.ValidateExpression` when you want structured diagnostics.

## Evaluation limits and cancellation

Each evaluation or render gets its own budget. A template shares that budget across its placeholders, conditions, functions, and nested loops.

| Limit | Default | What it counts |
| --- | ---: | --- |
| `MaxInputLength` | 65,536 | Expression or template source length in UTF-16 code units. |
| `MaxEvaluationSteps` | 100,000 | Evaluated expression and template nodes, context path segments, and loop iterations, plus work such as aggregate items and characters processed or added by built-ins. |
| `MaxLoopIterations` | 10,000 | Total iterations across all loops in one render. |
| `MaxTemplateOutputLength` | 1,048,576 | Rendered UTF-16 code units, including literal text and substitutions. |

Set limits when constructing an evaluator. A limit of zero permits zero units of that resource. Exceeding a limit throws `EvaluationLimitExceededException`, which exposes `LimitName` and `Limit`.

~~~csharp
using var cancellation = new System.Threading.CancellationTokenSource(System.TimeSpan.FromSeconds(2));
var limited = new ExpressionEvaluator(new EvaluationLimits
{
    MaxInputLength = 8_192,
    MaxEvaluationSteps = 20_000,
    MaxLoopIterations = 500,
    MaxTemplateOutputLength = 32_768
});

var limitedTemplates = new TemplateEngine(limited);
string output = limitedTemplates.Evaluate("Hello {{ name }}", context, cancellation.Token);
object? value = limited.Evaluate("val + 1", context, cancellation.Token);
~~~

Cancellation throws `OperationCanceledException`. It is cooperative. A synchronous host callback, property getter, or enumerator call must return before the engine can resume checking the token.

## Build and test

Run from the repository root with the .NET 10 SDK.

~~~sh
dotnet build src/Kaiza.Expressions.slnx
dotnet test src/Kaiza.Expressions.slnx
~~~

The solution contains the [expression library](src/Kaiza.Expressions/) and its [xUnit tests](src/Kaiza.Expressions.Tests/).

## License

[Apache License 2.0](LICENSE)
