using Microsoft.Extensions.Configuration;

namespace Judge.Features.JudgeTracesForAxialCode;

/// <summary>
/// How the judge's consistency and confidence metrics are measured, read from the <c>Judge:Metrics</c>
/// configuration section (environment variables <c>Judge__Metrics__*</c>).
/// </summary>
public sealed record JudgeMetricsSettings
{
    public const string SectionName = "Judge:Metrics";

    /// <summary>How many times every item is judged (N_RUNS). The verdict and consistency come from these runs.</summary>
    public int Runs { get; init; } = 100;

    /// <summary>
    /// How many of the runs that gave the majority verdict get a prefill call to measure the confidence
    /// (CONFIDENCE_RUNS), picked at random. All of them are used when there are fewer.
    /// </summary>
    public int ConfidenceRuns { get; init; } = 20;

    /// <summary>Words that start the conclusion of a reasoning; the prefill cuts the reasoning before the first one.</summary>
    public IReadOnlyList<string> ConclusionMarkers { get; init; } = VerdictConfidence.DefaultConclusionMarkers;

    /// <summary>How many of an item's calls may be in flight at once (MAX_CONCURRENCY).</summary>
    /// <remarks>For Ollama the server-wide limit <c>AI:Ollama:MaxConcurrentRequests</c> applies on top of this.</remarks>
    public int MaxConcurrency { get; init; } = 4;

    /// <summary>How many next-token candidates (top_logprobs) the prefill call asks for; providers allow at most 20.</summary>
    public int TopLogprobs { get; init; } = 20;

    /// <summary>Sampling temperature of the judge runs; null keeps the model's default (above 0 for the supported models).</summary>
    public float? Temperature { get; init; }

    /// <summary>How often a run that hit a rate limit (HTTP 429) is retried, with exponential backoff.</summary>
    public int MaxRateLimitRetries { get; init; } = 5;

    public static JudgeMetricsSettings FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var defaults = new JudgeMetricsSettings();
        var markers = section.GetSection("ConclusionMarkers").Get<string[]>();
        return new JudgeMetricsSettings
        {
            Runs = Math.Max(1, section.GetValue("Runs", defaults.Runs)),
            ConfidenceRuns = Math.Max(0, section.GetValue("ConfidenceRuns", defaults.ConfidenceRuns)),
            ConclusionMarkers = markers is { Length: > 0 } ? markers : defaults.ConclusionMarkers,
            MaxConcurrency = Math.Max(1, section.GetValue("MaxConcurrency", defaults.MaxConcurrency)),
            TopLogprobs = Math.Clamp(section.GetValue("TopLogprobs", defaults.TopLogprobs), 1, 20),
            Temperature = section.GetValue<float?>("Temperature"),
            MaxRateLimitRetries = Math.Max(0, section.GetValue("MaxRateLimitRetries", defaults.MaxRateLimitRetries)),
        };
    }
}
