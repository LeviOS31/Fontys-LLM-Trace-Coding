using Judge.Features.JudgeTracesForAxialCode;
using Shouldly;

namespace Judge.Tests.Features.JudgeTracesForAxialCode;

public class JudgeConsistencyTests
{
    // t = true, f = false, x = failed repetition
    private static List<bool?> Verdicts(string pattern) =>
        pattern
            .Select(c =>
                c switch
                {
                    't' => true,
                    'f' => (bool?)false,
                    _ => null,
                }
            )
            .ToList();

    [Theory]
    [InlineData("ttttt", true, 5, 5, 100)]
    [InlineData("fffff", false, 5, 5, 100)] // the same answer every time, whichever it is
    [InlineData("ttttf", true, 4, 5, 80)]
    [InlineData("fftff", false, 4, 5, 80)]
    [InlineData("tftft", true, 3, 5, 60)]
    [InlineData("tttxx", true, 3, 3, 100)] // failed repetitions are left out
    [InlineData("ttfxx", true, 2, 3, 66.666666666666671)]
    public void ScoresTheShareThatAgreesWithTheMajority(
        string pattern,
        bool verdict,
        int agreeing,
        int successful,
        double score
    )
    {
        var summary = JudgeConsistency.Summarise(Verdicts(pattern))!;

        summary.Verdict.ShouldBe(verdict);
        summary.Agreeing.ShouldBe(agreeing);
        summary.Successful.ShouldBe(successful);
        summary.IsTie.ShouldBeFalse();
        summary.Score.ShouldBe(score, 1e-9);
    }

    [Theory]
    [InlineData("tfftx", true)]
    [InlineData("ftxtf", false)]
    public void ATieScores50AndTakesTheFirstVerdict(string pattern, bool firstVerdict)
    {
        var summary = JudgeConsistency.Summarise(Verdicts(pattern))!;

        summary.IsTie.ShouldBeTrue();
        summary.Verdict.ShouldBe(firstVerdict);
        summary.Score.ShouldBe(50);
    }

    [Fact]
    public void WhenEveryRepetitionFailed_ReturnNull()
    {
        JudgeConsistency.Summarise(Verdicts("xxxxx")).ShouldBeNull();
    }
}
