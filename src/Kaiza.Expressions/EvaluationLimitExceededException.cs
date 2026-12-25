namespace Kaiza.Expressions;

/// <summary>Indicates that an evaluation exceeded a configured resource limit.</summary>
public sealed class EvaluationLimitExceededException : InvalidOperationException
{
    internal EvaluationLimitExceededException(string limitName, int limit)
        : base($"Evaluation exceeded {limitName} ({limit}).")
    {
        LimitName = limitName;
        Limit = limit;
    }

    public string LimitName { get; }

    public int Limit { get; }
}
