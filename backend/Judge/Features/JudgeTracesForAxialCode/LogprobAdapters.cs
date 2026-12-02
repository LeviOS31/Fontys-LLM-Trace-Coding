using OpenAI.Chat;
using OllamaLogprob = OllamaSharp.Models.Logprob;

namespace Judge.Features.JudgeTracesForAxialCode;

/// <summary>Converts each provider's log probability format into <see cref="TokenLogprob"/>s.</summary>
public static class LogprobAdapters
{
    /// <summary>OpenAI-compatible providers (OpenRouter, Gemini): read from the raw chat completion.</summary>
    public static IReadOnlyList<TokenLogprob> FromOpenAi(ChatCompletion completion) =>
        completion
            .ContentTokenLogProbabilities.Select(t => new TokenLogprob(
                t.Token,
                t.LogProbability,
                t.TopLogProbabilities.Select(a => new TokenAlternative(a.Token, a.LogProbability)).ToList()
            ))
            .ToList();

    /// <summary>Ollama: the log probabilities streamed with a generate response.</summary>
    public static IReadOnlyList<TokenLogprob> FromOllama(IEnumerable<OllamaLogprob> logprobs) =>
        logprobs
            .Select(t => new TokenLogprob(
                t.Token ?? string.Empty,
                t.LogProbability ?? double.NegativeInfinity,
                (t.TopLogprobs ?? [])
                    .Select(a => new TokenAlternative(
                        a.Token ?? string.Empty,
                        a.LogProbability ?? double.NegativeInfinity
                    ))
                    .ToList()
            ))
            .ToList();
}
