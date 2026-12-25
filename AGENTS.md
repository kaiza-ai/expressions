# Repository guidance

Kaiza Expressions is a standalone C# library targeting .NET 10. Keep it independent of workflow engines and their data models.

## Layout

- `src/Kaiza.Expressions.slnx` contains the library and test projects.
- `src/Kaiza.Expressions/ExpressionEvaluator.cs` exposes expression parsing, validation, evaluation, and function registration.
- `src/Kaiza.Expressions/TemplateEngine.cs` exposes template parsing, validation, and evaluation using a supplied `ExpressionEvaluator`.
- `ExpressionLexer.cs`, `ExpressionParser.cs`, and `Syntax.cs` define the expression grammar and AST. `TemplateParser.cs` parses template syntax, and `TemplateRenderer.cs` handles rendering and loop scope.
- `src/Kaiza.Expressions/Functions/` contains built-ins grouped by type under `Kaiza.Expressions.Functions`.
- `src/Kaiza.Expressions.Tests/` contains xUnit tests that exercise the public evaluator.

## Working in this repository

- Follow the existing C# conventions and nullable annotations.
- Add built-ins in the appropriate function class and register them through the evaluator. Keep direct calls, pipes, and templates on the same function registry.
- Preserve operator precedence, Boolean short-circuiting, and template scoping when extending the grammar or renderer.
- Put regression tests alongside the relevant feature. For new built-ins, cover direct and pipe calls when both forms apply.
- Update `README.md` when user-facing syntax or behavior changes.

## Verification

Run these commands from the repository root.

~~~sh
dotnet build src/Kaiza.Expressions.slnx
dotnet test src/Kaiza.Expressions.slnx
~~~

If the environment blocks the test runner's local socket, run the xUnit executable in-process after building the default Debug configuration.

~~~sh
dotnet src/Kaiza.Expressions.Tests/bin/Debug/net10.0/Kaiza.Expressions.Tests.dll
~~~
