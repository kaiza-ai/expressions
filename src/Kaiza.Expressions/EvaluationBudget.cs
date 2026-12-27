namespace Kaiza.Expressions;

internal sealed class EvaluationBudget(EvaluationLimits limits, CancellationToken cancellationToken)
{
    private int _remainingSteps = limits.MaxEvaluationSteps;
    private int _remainingIterations = limits.MaxLoopIterations;

    internal CancellationToken CancellationToken => cancellationToken;

    internal int MaxTemplateOutputLength => limits.MaxTemplateOutputLength;

    internal void CheckInput(int length)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (length > limits.MaxInputLength)
            throw new EvaluationLimitExceededException(nameof(limits.MaxInputLength), limits.MaxInputLength);
    }

    internal void CheckSteps(long steps)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (steps > _remainingSteps)
            throw new EvaluationLimitExceededException(nameof(limits.MaxEvaluationSteps), limits.MaxEvaluationSteps);
    }

    internal void ChargeSteps(long steps = 1)
    {
        CheckSteps(steps);
        _remainingSteps -= (int)steps;
    }

    internal void ChargeIteration()
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_remainingIterations == 0)
            throw new EvaluationLimitExceededException(nameof(limits.MaxLoopIterations), limits.MaxLoopIterations);

        _remainingIterations--;
        ChargeSteps();
    }

    internal void CheckOutput(int currentLength, int additionalLength)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (additionalLength > limits.MaxTemplateOutputLength - currentLength)
            throw new EvaluationLimitExceededException(nameof(limits.MaxTemplateOutputLength), limits.MaxTemplateOutputLength);
    }
}
