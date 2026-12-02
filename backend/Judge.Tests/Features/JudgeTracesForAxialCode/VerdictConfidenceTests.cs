// The OpenAI model factory overloads used to build test completions are marked experimental.
#pragma warning disable OPENAI001
using Judge.Features.JudgeTracesForAxialCode;
using OllamaSharp.Models;
using OpenAI.Chat;
using Shouldly;

namespace Judge.Tests.Features.JudgeTracesForAxialCode;

public class VerdictConfidenceTests
{
    private static TokenLogprob Token(
        string token,
        double probability,
        params (string Token, double Probability)[] alternatives
    ) =>
        new(
            token,
            Math.Log(probability),
            alternatives.Select(a => new TokenAlternative(a.Token, Math.Log(a.Probability))).ToList()
        );

    /// <summary>Tokens for {"reasoning": "...", "result": &lt;verdict token&gt;}.</summary>
    private static List<TokenLogprob> Response(TokenLogprob verdictToken) =>
        [
            Token("{\"", 1),
            Token("reasoning", 1),
            Token("\":", 1),
            Token(" \"", 1),
            Token("The answer is true", 0.4, ("The", 0.4), ("It", 0.3)), // reasoning tokens must be ignored
            Token("\",", 1),
            Token(" \"", 1),
            Token("result", 1),
            Token("\":", 1),
            verdictToken,
            Token("}", 1),
        ];

    [Fact]
    public void UsesTheProbabilityOfTheVerdictToken()
    {
        var tokens = Response(Token(" true", 0.97, (" true", 0.97), (" false", 0.03)));

        VerdictConfidence.Compute(tokens, verdict: true)!.Value.ShouldBe(0.97, 1e-9);
    }

    [Fact]
    public void SumsSpellingVariantsOfTheSameAnswer()
    {
        // The model spreads "yes" over several tokens; only grouping them shows it is 90% sure.
        var tokens = Response(Token("yes", 0.5, ("yes", 0.5), ("Yes", 0.3), (" yes!", 0.1), ("no", 0.1)));

        VerdictConfidence.Compute(tokens, verdict: true)!.Value.ShouldBe(0.9, 1e-9);
    }

    [Fact]
    public void ReportsLowConfidenceForAFalseVerdict()
    {
        var tokens = Response(Token("false", 0.55, ("false", 0.55), ("true", 0.45)));

        VerdictConfidence.Compute(tokens, verdict: false)!.Value.ShouldBe(0.55, 1e-9);
    }

    [Fact]
    public void CountsTheChosenTokenWhenTheProviderLeavesItOutOfTheAlternatives()
    {
        var tokens = Response(Token("true", 0.8, ("false", 0.2)));

        VerdictConfidence.Compute(tokens, verdict: true)!.Value.ShouldBe(0.8, 1e-9);
    }

    [Fact]
    public void FindsAVerdictTokenThatIncludesTheColon()
    {
        var tokens = new List<TokenLogprob>
        {
            Token("{\"result", 1),
            Token("\":true", 0.9, ("\":true", 0.9), ("\":false", 0.1)),
            Token(",\"reasoning\":\"x\"}", 1),
        };

        VerdictConfidence.Compute(tokens, verdict: true)!.Value.ShouldBe(0.9, 1e-9);
    }

    [Fact]
    public void ReadsTheVerdictWhenItComesBeforeTheReasoning()
    {
        // {"result": false, "reasoning": "The \"result\" field ..."}: a quoted word inside the reasoning is escaped,
        // so it is not mistaken for the key.
        var tokens = new List<TokenLogprob>
        {
            Token("{\"", 1),
            Token("result", 1),
            Token("\":", 1),
            Token(" false", 0.74, (" false", 0.74), (" true", 0.26)),
            Token(",", 1),
            Token(" \"reasoning\": \"The \\\"result\\\" of the policy lookup is vague.\"}", 1),
        };

        VerdictConfidence.Compute(tokens, verdict: false)!.Value.ShouldBe(0.74, 1e-9);
    }

    [Fact]
    public void ReturnsNullWhenThereIsNoResultKey()
    {
        VerdictConfidence.Compute([Token("true", 0.9)], verdict: true).ShouldBeNull();
    }

    [Fact]
    public void ReturnsNullWhenTheTokenDoesNotSpellTheParsedVerdict()
    {
        var tokens = Response(Token("true", 0.9));

        VerdictConfidence.Compute(tokens, verdict: false).ShouldBeNull();
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData(" True", true)]
    [InlineData("tr", true)]
    [InlineData("Yes!", true)]
    [InlineData("false", false)]
    [InlineData(" FALSE", false)]
    [InlineData("no.", false)]
    [InlineData("maybe", null)]
    [InlineData(" ", null)]
    [InlineData("\":", null)]
    public void ToAnswer_NormalisesTokens(string token, bool? expected)
    {
        VerdictConfidence.ToAnswer(token).ShouldBe(expected);
    }

    [Fact]
    public void FromOpenAi_MapsTokensAndAlternatives()
    {
        var completion = OpenAIChatModelFactory.ChatCompletion(
            contentTokenLogProbabilities:
            [
                OpenAIChatModelFactory.ChatTokenLogProbabilityDetails(
                    token: "true",
                    logProbability: -0.1f,
                    topLogProbabilities: [OpenAIChatModelFactory.ChatTokenTopLogProbabilityDetails("false", -2.3f)]
                ),
            ]
        );

        var token = LogprobAdapters.FromOpenAi(completion).Single();

        token.Token.ShouldBe("true");
        token.LogProbability.ShouldBe(-0.1, 1e-6);
        token.TopAlternatives.Single().Token.ShouldBe("false");
    }

    [Fact]
    public void FromOllama_TreatsMissingLogProbabilityAsZeroProbability()
    {
        var logprob = new Logprob
        {
            Token = "true",
            LogProbability = null,
            TopLogprobs = [new Logprob { Token = "false", LogProbability = -1 }],
        };

        var token = LogprobAdapters.FromOllama([logprob]).Single();

        Math.Exp(token.LogProbability).ShouldBe(0);
        token.TopAlternatives.Single().LogProbability.ShouldBe(-1);
    }
}
