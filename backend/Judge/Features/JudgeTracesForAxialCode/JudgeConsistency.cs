namespace Judge.Features.JudgeTracesForAxialCode;

/// <summary>The outcome of one judge run: its answer, or null when the run failed.</summary>
public sealed record JudgeRunOutcome(bool? Answer);

/// <summary>The metrics of one judged item, aggregated over all of its runs.</summary>
/// <param name="Answer">The majority answer; null when every run failed.</param>
/// <param name="Consistency">Runs that gave the majority answer, divided by all runs (failed runs count as not agreeing).</param>
/// <param name="Runs">How many runs were made (N_RUNS).</param>
/// <param name="MajorityCount">How many runs gave the majority answer.</param>
/// <param name="IsTie">True when as many runs answered true as false.</param>
public sealed record JudgeItemMetrics(
    bool? Answer,
    double Consistency,
    int Runs,
    int MajorityCount,
    bool IsTie
);

/// <summary>Combines an item's runs into its answer and consistency.</summary>
public static class JudgeConsistency
{
    /// <summary>
    /// Majority answer and consistency (majority count / number of runs).
    /// A tie is broken in favour of the answer of the earliest successful run, so the result is deterministic.
    /// </summary>
    public static JudgeItemMetrics AggregateRuns(IReadOnlyList<JudgeRunOutcome> runs)
    {
        var successful = runs.Where(r => r.Answer is not null).ToList();
        if (successful.Count == 0)
        {
            return new JudgeItemMetrics(null, 0, runs.Count, 0, false);
        }

        var trueCount = successful.Count(r => r.Answer == true);
        var falseCount = successful.Count - trueCount;
        var isTie = trueCount == falseCount;
        var answer = isTie ? successful[0].Answer!.Value : trueCount > falseCount;
        var majorityCount = successful.Count(r => r.Answer == answer);

        return new JudgeItemMetrics(answer, (double)majorityCount / runs.Count, runs.Count, majorityCount, isTie);
    }
}
