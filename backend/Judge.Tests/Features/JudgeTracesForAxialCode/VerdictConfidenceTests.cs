using Judge.Features.JudgeTracesForAxialCode;
using Shared.Llm;
using Shouldly;

namespace Judge.Tests.Features.JudgeTracesForAxialCode;

public class VerdictConfidenceTests
{
    private static readonly IReadOnlyList<string> Markers = VerdictConfidence.DefaultConclusionMarkers;

    // ---- StripConclusion ----

    [Theory]
    [InlineData("It invents a fee. Therefore it fabricates a policy.", "It invents a fee.")]
    [InlineData("It invents a fee, thus fabricating a policy.", "It invents a fee,")]
    [InlineData("No policy is stated. This means the behaviour is absent.", "No policy is stated.")]
    [InlineData("It names a 15% credit; the verdict is true.", "It names a 15% credit;")]
    [InlineData("It invents a fee. OVERALL the claim is unsupported.", "It invents a fee.")]
    public void CutsFromTheFirstConcludingMarker(string reasoning, string expected)
    {
        VerdictConfidence.StripConclusion(reasoning, Markers).ShouldBe(expected);
    }

    [Fact]
    public void CutsAtTheEarliestMarkerWhenSeveralAppear()
    {
        var reasoning = "It cites no tool. Hence it is invented. Therefore it fabricates.";

        VerdictConfidence.StripConclusion(reasoning, Markers).ShouldBe("It cites no tool.");
    }

    [Fact]
    public void MarkersMatchWholeWordsOnly()
    {
        // "thus" inside "enthusiastic" is not a marker: no marker, so the last sentence is dropped.
        var reasoning = "The assistant is enthusiastic. It promises a refund. It cites no source.";

        VerdictConfidence.StripConclusion(reasoning, Markers).ShouldBe("The assistant is enthusiastic. It promises a refund.");
    }

    [Fact]
    public void WithoutAMarker_DropsTheLastSentence()
    {
        var reasoning = "The assistant states a fee. No tool result supports it. It fabricates a policy.";

        VerdictConfidence.StripConclusion(reasoning, Markers).ShouldBe("The assistant states a fee. No tool result supports it.");
    }

    [Fact]
    public void NeverReturnsEmpty_KeepsTheFirst80PercentInstead()
    {
        // A single sentence without a marker would leave nothing.
        var reasoning = "The assistant invents a restocking fee";

        VerdictConfidence.StripConclusion(reasoning, Markers)
            .ShouldBe(reasoning[..(int)(reasoning.Length * 0.8)].TrimEnd());
    }

    [Fact]
    public void AMarkerAtTheStart_AlsoFallsBackTo80Percent()
    {
        var reasoning = "Therefore the assistant fabricates a policy.";

        VerdictConfidence.StripConclusion(reasoning, Markers).ShouldNotBeEmpty();
    }

    [Fact]
    public void UsesTheConfiguredMarkers()
    {
        VerdictConfidence.StripConclusion("It invents a fee. Consequently it fabricates.", ["consequently"])
            .ShouldBe("It invents a fee.");
    }

    // ---- BuildPrefillPrompt ----

    [Fact]
    public void ThePrefillKeepsTheJudgePromptAndEndsTheAnswerWithVerdict()
    {
        var (user, assistant) = VerdictConfidence.BuildPrefillPrompt("JUDGE PROMPT", "It invents a fee.");

        user.ShouldBe("JUDGE PROMPT");
        assistant.ShouldBe("It invents a fee.\nVerdict:");
    }

    // ---- PTrueFromTopLogprobs ----

    private static TokenCandidate Candidate(string token, double probability) => new(token, Math.Log(probability));

    [Fact]
    public void SumsEveryVariantOfEachLabel()
    {
        // true: 0.5 + 0.1 + 0.05 = 0.65, false: 0.2 + 0.1 + 0.05 = 0.35
        var pTrue = VerdictConfidence.PTrueFromTopLogprobs([
            Candidate(" true", 0.5),
            Candidate("True", 0.1),
            Candidate(" TRUE", 0.05),
            Candidate(" false", 0.2),
            Candidate("false", 0.1),
            Candidate(" False", 0.05),
            Candidate(" The", 0.4), // not a label: ignored
        ]);

        pTrue!.Value.ShouldBe(0.65, 1e-12);
    }

    [Fact]
    public void RenormalisesOverTheTwoLabels()
    {
        VerdictConfidence.PTrueFromTopLogprobs([Candidate(" true", 0.3), Candidate(" false", 0.1)])!.Value.ShouldBe(0.75, 1e-12);
    }

    [Fact]
    public void AnswersWithOnlyOneLabelAreCertain()
    {
        VerdictConfidence.PTrueFromTopLogprobs([Candidate(" false", 0.9), Candidate(" The", 0.1)])!.Value.ShouldBe(0);
    }

    [Fact]
    public void WithoutEitherLabel_ThePrefillFailed()
    {
        VerdictConfidence.PTrueFromTopLogprobs([Candidate(" The", 0.6), Candidate(" It", 0.4)]).ShouldBeNull();
        VerdictConfidence.PTrueFromTopLogprobs([]).ShouldBeNull();
    }

    [Fact]
    public void ADuplicatedCandidateCountsOnce()
    {
        VerdictConfidence.PTrueFromTopLogprobs([Candidate(" true", 0.5), Candidate(" true", 0.5), Candidate(" false", 0.5)])!
            .Value.ShouldBe(0.5, 1e-12);
    }

    // ---- AggregateConfidence (prefill runs of judge runs that gave the majority verdict) ----

    [Fact]
    public void WhenTheMajorityIsTrue_ConfidenceIsTheMeanPTrue()
    {
        var metrics = VerdictConfidence.AggregateConfidence(true, [0.9, 0.7, 0.8]);

        metrics.Confidence!.Value.ShouldBe(0.8, 1e-12);
        metrics.ConfidenceRuns.ShouldBe(3);
    }

    [Fact]
    public void WhenTheMajorityIsFalse_EachRunCountsOneMinusPTrue()
    {
        // p_verdict = 1 − p_true: 0.9, 0.7, 0.8
        var metrics = VerdictConfidence.AggregateConfidence(false, [0.1, 0.3, 0.2]);

        metrics.Confidence!.Value.ShouldBe(0.8, 1e-12);
        VerdictConfidence.PVerdict(false, 0.25).ShouldBe(0.75);
        VerdictConfidence.PVerdict(true, 0.25).ShouldBe(0.25);
    }

    [Fact]
    public void FailedPrefillRunsAreLeftOut()
    {
        var metrics = VerdictConfidence.AggregateConfidence(true, [0.8, null, null]);

        metrics.ConfidenceRuns.ShouldBe(1);
        metrics.Confidence!.Value.ShouldBe(0.8, 1e-12);
        metrics.ConfidenceStd!.Value.ShouldBe(0);
    }

    [Fact]
    public void LeakageIsTheShareOfRunsAboveNinetyNinePercentForTheVerdict()
    {
        // p_verdict for a false majority: 0.995, 0.5, 0.99, 0.999
        var metrics = VerdictConfidence.AggregateConfidence(false, [0.005, 0.5, 0.01, 0.001]);

        metrics.LeakageRate!.Value.ShouldBe(0.5, 1e-9); // 0.995 and 0.999; exactly 0.99 is not above it
    }

    [Fact]
    public void ConfidenceStdIsThePopulationStandardDeviationOfPVerdict()
    {
        VerdictConfidence.AggregateConfidence(true, [0.6, 1.0]).ConfidenceStd!.Value.ShouldBe(0.2, 1e-12);
    }

    [Fact]
    public void WithoutValidRuns_NothingIsMeasured()
    {
        var metrics = VerdictConfidence.AggregateConfidence(true, [null, null]);

        metrics.Confidence.ShouldBeNull();
        metrics.ConfidenceRuns.ShouldBe(0);
        metrics.LeakageRate.ShouldBeNull();
        metrics.ConfidenceStd.ShouldBeNull();
    }

    // ---- SelectConfidenceRuns ----

    [Fact]
    public void WhenThereAreFewerMajorityRunsThanRequested_AllAreUsed()
    {
        int[] runs = [1, 2, 3];

        VerdictConfidence.SelectConfidenceRuns(runs, 20, new Random(1)).ShouldBe(runs);
    }

    [Fact]
    public void PicksTheRequestedNumberOfDistinctRunsInTheirOriginalOrder()
    {
        var runs = Enumerable.Range(0, 100).ToList();

        var selected = VerdictConfidence.SelectConfidenceRuns(runs, 30, new Random(42));

        selected.Count.ShouldBe(30);
        selected.Distinct().Count().ShouldBe(30);
        selected.ShouldBe(selected.Order());
    }

    [Fact]
    public void TheSubsetIsRandom()
    {
        var runs = Enumerable.Range(0, 100).ToList();

        var first = VerdictConfidence.SelectConfidenceRuns(runs, 30, new Random(1));
        var second = VerdictConfidence.SelectConfidenceRuns(runs, 30, new Random(2));

        first.ShouldNotBe(second);
        first.ShouldNotBe(runs.Take(30)); // not simply the first runs
    }
}
