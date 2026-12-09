using Shared.Models;

namespace Judge.Features.JudgeTracesForAxialCode;

public record JudgeTracesForAxialCodeResponse
{
    public required Guid JudgeCollectionId { get; init; }
    public required IEnumerable<IEnumerable<TraceJudgeResultViewModel>> Results { get; init; }
}

/// <summary>One judged item: the majority answer of all its runs, with the consistency and confidence metrics.</summary>
public record TraceJudgeResultViewModel
{
    public required Guid TraceId { get; init; }
    public required Guid JudgeTemplateId { get; init; }
    public required string Status { get; init; } // "Success" | "Error"
    public string? Verdict { get; init; } // majority answer: "True" | "False", null when Status is "Error"
    public string? Reasoning { get; init; } // reasoning of the first run that gave the majority answer
    public string? Error { get; init; }
    public bool JudgingTrace { get; init; } // true if the trace is judged, false if raw LLM data is judged

    /// <summary>
    /// Runs that gave the majority answer, divided by all runs (0-1). Failed runs count as not agreeing.
    /// Null for results judged before consistency was measured.
    /// </summary>
    public double? Consistency { get; init; }

    /// <summary>
    /// How firmly the judge runs that agree with the verdict support it: the mean probability they give to the verdict,
    /// read before their reasoning states its conclusion (from up to CONFIDENCE_RUNS of them). Complements consistency
    /// (how many runs agree). A relative score, not a calibrated probability. Null when it could not be measured.
    /// </summary>
    public double? Confidence { get; init; }

    /// <summary>How many prefill runs gave a valid probability.</summary>
    public int? ConfidenceRuns { get; init; }

    /// <summary>Share of valid prefill runs above 0.99 (the stripped reasoning may still carry its conclusion).</summary>
    public double? LeakageRate { get; init; }

    /// <summary>Standard deviation of the prefill runs' probabilities for the verdict.</summary>
    public double? ConfidenceStd { get; init; }

    /// <summary>How many times the item was judged (N_RUNS).</summary>
    public int? NRuns { get; init; }

    /// <summary>True when as many runs answered true as false; the answer is then the earliest successful run's.</summary>
    public bool IsTie { get; init; }

    /// <summary>Every run's outcome, in order; null for results judged before runs were stored.</summary>
    public List<JudgeRunViewModel>? Runs { get; init; }

    /// <summary>Safety review of the judge output (once per item, on the stored reasoning); null when it is off.</summary>
    public OutputSafetyReview? SafetyReview { get; init; }
}

/// <summary>One run of the judge on an item. Its reasoning is not stored to keep a 100-run result small.</summary>
public record JudgeRunViewModel
{
    public required string Status { get; init; } // "Success" | "Error"
    public string? Verdict { get; init; } // "True" | "False", null when Status is "Error"
    public string? Error { get; init; }
}
