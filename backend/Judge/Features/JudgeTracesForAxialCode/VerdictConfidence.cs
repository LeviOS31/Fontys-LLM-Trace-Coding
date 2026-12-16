using System.Text.RegularExpressions;
using Shared.Llm;

namespace Judge.Features.JudgeTracesForAxialCode;

/// <summary>The confidence of one item, from the prefill runs of judge runs that gave the majority verdict.</summary>
/// <param name="Confidence">Mean p_verdict: how firmly the agreeing runs support the verdict; null without valid prefill runs.</param>
/// <param name="ConfidenceRuns">How many prefill runs were valid.</param>
/// <param name="LeakageRate">Share of valid runs with p_verdict above 0.99: the stripped reasoning may still carry its conclusion.</param>
/// <param name="ConfidenceStd">Standard deviation of p_verdict over the valid runs (population; 0 for a single run).</param>
public sealed record ConfidenceMetrics(double? Confidence, int ConfidenceRuns, double? LeakageRate, double? ConfidenceStd);

/// <summary>
/// Confidence read from the verdict probability before the judge commits to it: the judge's own reasoning is
/// replayed without its concluding statement, followed by "Verdict:", and the next token's probabilities of
/// true and false are read. After the full reasoning the verdict would be ~100% likely, which says nothing.
/// The prefill is measurement only: the verdict and consistency always come from the normal judge runs.
/// Only runs that gave the majority verdict are measured, so confidence complements consistency: consistency
/// says how many runs agree, confidence how firmly the agreeing runs support the verdict.
/// </summary>
public static class VerdictConfidence
{
    public static readonly IReadOnlyList<string> DefaultConclusionMarkers =
    [
        "therefore",
        "thus",
        "hence",
        "so the",
        "in conclusion",
        "this constitutes",
        "this means",
        "the verdict",
        "the answer is",
        "overall",
    ];

    private static readonly string[] TrueLabels = [" true", "true", " True", "True", " TRUE"];
    private static readonly string[] FalseLabels = [" false", "false", " False", "False", " FALSE"];

    private const double LeakageThreshold = 0.99;

    /// <summary>
    /// Removes the conclusion from a reasoning: cuts from the first concluding marker (whole words, any case) to
    /// the end; without a marker, drops the last sentence. Never returns an empty text: if nothing would be left,
    /// the first 80% of the reasoning is kept.
    /// </summary>
    public static string StripConclusion(string reasoning, IReadOnlyList<string> markers)
    {
        var cut = -1;
        foreach (var marker in markers.Where(m => !string.IsNullOrWhiteSpace(m)))
        {
            var match = Regex.Match(
                reasoning,
                $@"\b{Regex.Escape(marker.Trim())}\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
            );
            if (match.Success && (cut < 0 || match.Index < cut))
            {
                cut = match.Index;
            }
        }

        var stripped = cut >= 0 ? reasoning[..cut] : WithoutLastSentence(reasoning);
        stripped = stripped.TrimEnd();
        return stripped.Length > 0 ? stripped : reasoning[..(int)(reasoning.Length * 0.8)].TrimEnd();
    }

    private static string WithoutLastSentence(string text)
    {
        var sentences = Regex.Matches(text.TrimEnd(), @"[^.!?]+(?:[.!?]+|$)\s*");
        return sentences.Count <= 1 ? string.Empty : string.Concat(sentences.Take(sentences.Count - 1).Select(s => s.Value));
    }

    /// <summary>
    /// The prefill conversation: the unchanged judge prompt as the user message, and the stripped reasoning
    /// followed by "Verdict:" as the start of the assistant's answer, which the model then continues.
    /// </summary>
    public static (string UserPrompt, string AssistantPrefix) BuildPrefillPrompt(string judgePrompt, string strippedReasoning) =>
        (judgePrompt, $"{strippedReasoning}\nVerdict:");

    /// <summary>
    /// P(true) among the true/false labels in the next token's top candidates: the probabilities of every spelling
    /// of a label (" true", "True", ...) are summed, then P(true) / (P(true) + P(false)). Returns null when
    /// neither label is among the candidates (the prefill failed).
    /// </summary>
    /// <remarks>true and false are single tokens for the models we use, with different first tokens.</remarks>
    public static double? PTrueFromTopLogprobs(IEnumerable<TokenCandidate> candidates)
    {
        double pTrue = 0;
        double pFalse = 0;
        foreach (var candidate in candidates.DistinctBy(c => c.Token))
        {
            var p = Math.Exp(candidate.LogProbability);
            if (TrueLabels.Contains(candidate.Token))
            {
                pTrue += p;
            }
            else if (FalseLabels.Contains(candidate.Token))
            {
                pFalse += p;
            }
        }

        return pTrue + pFalse > 0 ? pTrue / (pTrue + pFalse) : null;
    }

    /// <summary>The probability a prefill run gives to the majority verdict: P(true), or 1 − P(true) when the majority is false.</summary>
    public static double PVerdict(bool majorityVerdict, double pTrue) => majorityVerdict ? pTrue : 1 - pTrue;

    /// <summary>
    /// Aggregates the prefill runs of the judge runs that gave the majority verdict. Each value is that run's
    /// P(true), or null when its prefill failed (no true/false label among the candidates); failed runs are left out.
    /// </summary>
    public static ConfidenceMetrics AggregateConfidence(bool majorityVerdict, IReadOnlyList<double?> pTrues)
    {
        var pVerdicts = pTrues.Where(p => p is not null).Select(p => PVerdict(majorityVerdict, p!.Value)).ToList();
        if (pVerdicts.Count == 0)
        {
            return new ConfidenceMetrics(null, 0, null, null);
        }

        var mean = pVerdicts.Average();
        return new ConfidenceMetrics(
            mean,
            pVerdicts.Count,
            (double)pVerdicts.Count(p => p > LeakageThreshold) / pVerdicts.Count,
            Math.Sqrt(pVerdicts.Average(p => (p - mean) * (p - mean)))
        );
    }

    /// <summary>
    /// A random subset of <paramref name="count"/> runs, in their original order; all runs when there are no more
    /// than <paramref name="count"/>.
    /// </summary>
    public static IReadOnlyList<T> SelectConfidenceRuns<T>(IReadOnlyList<T> runs, int count, Random random)
    {
        if (runs.Count <= count)
        {
            return runs;
        }

        var chosen = Enumerable.Range(0, runs.Count).OrderBy(_ => random.Next()).Take(count).Order();
        return chosen.Select(i => runs[i]).ToList();
    }
}
