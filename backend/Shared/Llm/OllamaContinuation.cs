using System.Text.Json.Nodes;

namespace Shared.Llm;

/// <summary>A candidate for the next token and its log probability.</summary>
public sealed record TokenCandidate(string Token, double LogProbability);

/// <summary>What the model would write next after an unfinished answer: the top candidates for one token.</summary>
/// <param name="Candidates">The most likely next tokens, most likely first; empty when Ollama returned none.</param>
/// <param name="InputTokens">Prompt tokens Ollama reported for the call.</param>
/// <param name="OutputTokens">Tokens generated (1, or 0 when the model stopped at once).</param>
public sealed record OllamaContinuation(IReadOnlyList<TokenCandidate> Candidates, long InputTokens, long OutputTokens)
{
    /// <summary>Reads a non-streamed <c>/api/chat</c> response that was asked for <c>logprobs</c>.</summary>
    public static OllamaContinuation FromChatResponse(JsonNode? response)
    {
        var candidates = new List<TokenCandidate>();
        if (response?["logprobs"] is JsonArray { Count: > 0 } logprobs && logprobs[0]?["top_logprobs"] is JsonArray top)
        {
            foreach (var candidate in top)
            {
                var token = candidate?["token"]?.GetValue<string>();
                var logprob = candidate?["logprob"]?.GetValue<double>();
                if (token is not null && logprob is not null)
                {
                    candidates.Add(new TokenCandidate(token, logprob.Value));
                }
            }
        }

        return new OllamaContinuation(
            candidates,
            response?["prompt_eval_count"]?.GetValue<long>() ?? 0,
            response?["eval_count"]?.GetValue<long>() ?? 0
        );
    }
}
