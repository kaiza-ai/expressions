namespace Kaiza.Expressions;

/// <summary>Resource limits applied independently to each expression evaluation or template render.</summary>
public sealed class EvaluationLimits
{
    /// <summary>Maximum expression or template source length, in UTF-16 code units.</summary>
    public int MaxInputLength { get; init; } = 65_536;

    /// <summary>Maximum units of evaluation work, shared by all expressions in a template.</summary>
    public int MaxEvaluationSteps { get; init; } = 100_000;

    /// <summary>Maximum total template loop iterations, including nested loops.</summary>
    public int MaxLoopIterations { get; init; } = 10_000;

    /// <summary>Maximum rendered template length, in UTF-16 code units.</summary>
    public int MaxTemplateOutputLength { get; init; } = 1_048_576;
}
