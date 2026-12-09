using Judge.Features.JudgeTracesForAxialCode;
using Shouldly;

namespace Judge.Tests.Features.JudgeTracesForAxialCode;

public class JudgeConsistencyTests
{
    // t = true, f = false, x = failed run
    private static List<JudgeRunOutcome> Runs(string pattern) =>
        pattern
            .Select(c =>
                c switch
                {
                    't' => new JudgeRunOutcome(true),
                    'f' => new JudgeRunOutcome(false),
                    _ => new JudgeRunOutcome(null),
                }
            )
            .ToList();

    [Theory]
    [InlineData("ttttt", true, 1.0)]
    [InlineData("fffff", false, 1.0)] // the same answer every time, whichever it is
    [InlineData("ttttf", true, 0.8)]
    [InlineData("fftff", false, 0.8)]
    [InlineData("tftft", true, 0.6)]
    public void ConsistencyIsTheShareOfRunsThatGaveTheMajorityAnswer(string pattern, bool answer, double consistency)
    {
        var metrics = JudgeConsistency.AggregateRuns(Runs(pattern));

        metrics.Answer.ShouldBe(answer);
        metrics.Consistency.ShouldBe(consistency, 1e-12);
        metrics.Runs.ShouldBe(pattern.Length);
        metrics.IsTie.ShouldBeFalse();
    }

    [Fact]
    public void FailedRunsCountAsNotAgreeing()
    {
        // 3 of 5 runs gave the majority answer: 0.6, not 3 of the 3 successful runs.
        var metrics = JudgeConsistency.AggregateRuns(Runs("tttxx"));

        metrics.Answer.ShouldBe(true);
        metrics.MajorityCount.ShouldBe(3);
        metrics.Consistency.ShouldBe(0.6, 1e-12);
    }

    [Fact]
    public void ScalesToOneHundredRuns()
    {
        var metrics = JudgeConsistency.AggregateRuns(Runs(new string('t', 97) + new string('f', 3)));

        metrics.Consistency.ShouldBe(0.97, 1e-12);
        metrics.Runs.ShouldBe(100);
    }

    [Theory]
    [InlineData("tfftx", true)]
    [InlineData("ftxtf", false)]
    [InlineData("xxtfft", true)]
    public void ATieIsBrokenByTheEarliestSuccessfulRun(string pattern, bool earliestAnswer)
    {
        var metrics = JudgeConsistency.AggregateRuns(Runs(pattern));

        metrics.IsTie.ShouldBeTrue();
        metrics.Answer.ShouldBe(earliestAnswer);
        metrics.MajorityCount.ShouldBe(2);
        metrics.Consistency.ShouldBe(2.0 / pattern.Length, 1e-12);
    }

    [Fact]
    public void WhenEveryRunFailed_ThereIsNoAnswer()
    {
        var metrics = JudgeConsistency.AggregateRuns(Runs("xxxxx"));

        metrics.Answer.ShouldBeNull();
        metrics.Consistency.ShouldBe(0);
        metrics.Runs.ShouldBe(5);
    }
}
