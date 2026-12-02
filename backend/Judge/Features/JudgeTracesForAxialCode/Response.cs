namespace Judge.Features.JudgeTracesForAxialCode;

public record JudgeTracesForAxialCodeResponse
{
    public required Guid JudgeCollectionId { get; init; }
    public required IEnumerable<IEnumerable<TraceJudgeResultViewModel>> Results { get; init; }
}

public record TraceJudgeResultViewModel
{
    public required Guid TraceId { get; init; }
    public required Guid JudgeTemplateId { get; init; }
    public required string Status { get; init; } // "Success" | "Error"
    public string? Verdict { get; init; } // "True" | "False", null when Status is "Error"
    public string? Reasoning { get; init; }
    public string? Error { get; init; }

    /// <summary>
    /// Probability (0-1) the judge gave to its verdict token, with spelling variants grouped.
    /// Null when the result failed or the provider returned no log probabilities.
    /// </summary>
    public double? Confidence { get; init; }
    public bool JudgingTrace { get; init; } // true if the trace is judged, false if raw LLM data is judged

    /// <summary>
    /// Share (0-100) of the repetitions that gave the same verdict, when consistency was checked.
    /// Null when it was not checked or every repetition failed.
    /// </summary>
    public double? Consistency { get; init; }

    /// <summary>True when as many repetitions said true as false; the verdict is then the first repetition's.</summary>
    public bool IsTie { get; init; }

    /// <summary>Every repetition's outcome when consistency was checked, otherwise null.</summary>
    public List<JudgeRepetitionViewModel>? Repetitions { get; init; }
}

/// <summary>One of the repeated judgements of the same item.</summary>
public record JudgeRepetitionViewModel
{
    public required string Status { get; init; } // "Success" | "Error"
    public string? Verdict { get; init; } // "True" | "False", null when Status is "Error"
    public string? Reasoning { get; init; }
    public double? Confidence { get; init; }
    public string? Error { get; init; }
}