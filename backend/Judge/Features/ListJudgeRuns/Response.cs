namespace Judge.Features.ListJudgeRuns;

public record ListJudgeRunsResponse
{
    public required IEnumerable<JudgeRunSummaryViewModel> JudgeRuns { get; init; }
    public required JudgeRunTotalsViewModel Totals { get; init; }
}

public record JudgeRunSummaryViewModel
{
    public required Guid JudgeRunId { get; init; }
    public Guid? JudgeTemplateId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required int TotalCount { get; init; }
    public required int TrueCount { get; init; }
    public required int FalseCount { get; init; }
    public required int FailedCount { get; init; }
    public string? Feedback { get; init; }

    /// <summary>Below this confidence (0-1) a verdict counts as low confidence.</summary>
    public const double LowConfidenceThreshold = 0.7;

    /// <summary>Average verdict confidence (0-1) over results that have one; null when none do.</summary>
    public double? AverageConfidence { get; init; }

    /// <summary>Number of results whose verdict confidence is below <see cref="LowConfidenceThreshold"/>.</summary>
    public int LowConfidenceCount { get; init; }

    /// <summary>Average consistency (0-100) over results judged repeatedly; null when consistency was not checked.</summary>
    public double? AverageConsistency { get; init; }

    /// <summary>Number of results whose repetitions did not all agree (consistency below 100).</summary>
    public int InconsistentCount { get; init; }
}

// Aggregated over ALL runs of the version, not just the returned page.
public record JudgeRunTotalsViewModel
{
    public required int Runs { get; init; }
    public required int TotalCount { get; init; }
    public required int TrueCount { get; init; }
    public required int FalseCount { get; init; }
    public required int FailedCount { get; init; }
}