namespace Judge.Features.JudgeTracesForAxialCode;

/// <summary>The outcome of judging the same item several times.</summary>
/// <param name="Verdict">The majority verdict; on a tie, the verdict of the first successful repetition.</param>
/// <param name="Agreeing">How many successful repetitions gave <paramref name="Verdict"/>.</param>
/// <param name="Successful">How many repetitions produced a verdict (failed repetitions are left out).</param>
/// <param name="IsTie">True when as many repetitions said true as said false.</param>
/// <param name="Score">Share of successful repetitions that agree with the verdict, from 0 to 100.</param>
public sealed record ConsistencySummary(bool Verdict, int Agreeing, int Successful, bool IsTie, double Score);

/// <summary>
/// Measures whether the judge gives the same verdict when it judges the same item repeatedly.
/// It does not measure whether the verdict is correct: 5 times "false" is 100% consistent.
/// </summary>
public static class JudgeConsistency
{
    /// <summary>How many times each item is judged when consistency is checked.</summary>
    public const int Repetitions = 5;

    /// <summary>Summarises the verdicts of the repetitions (null = the repetition failed); null when all failed.</summary>
    public static ConsistencySummary? Summarise(IReadOnlyList<bool?> verdicts)
    {
        var successful = verdicts.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        if (successful.Count == 0)
        {
            return null;
        }

        var trueCount = successful.Count(v => v);
        var falseCount = successful.Count - trueCount;
        var isTie = trueCount == falseCount;
        var verdict = isTie ? successful[0] : trueCount > falseCount;
        var agreeing = verdict ? trueCount : falseCount;

        return new ConsistencySummary(verdict, agreeing, successful.Count, isTie, 100.0 * agreeing / successful.Count);
    }
}
