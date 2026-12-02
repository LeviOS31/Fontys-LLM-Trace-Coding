namespace Judge.Features.JudgeTracesForAxialCode;

/// <summary>One generated token with its log probability and the most likely alternatives at that position.</summary>
public sealed record TokenLogprob(string Token, double LogProbability, IReadOnlyList<TokenAlternative> TopAlternatives);

/// <summary>A candidate token the model could have generated instead.</summary>
public sealed record TokenAlternative(string Token, double LogProbability);

/// <summary>
/// Computes how confident the judge was in its verdict, from token log probabilities.
/// Only the verdict token (the value after <c>"result":</c>) is used, not the reasoning tokens.
/// </summary>
public static class VerdictConfidence
{
    /// <summary>How many alternative tokens to request from the provider for every position.</summary>
    public const int TopAlternativeCount = 5;

    private const string ResultKey = "\"result\"";

    /// <summary>
    /// Returns the probability (0-1) the model gave to its chosen verdict, or null when it cannot be determined.
    /// Alternatives that spell the same answer ("true", " true", "True", "yes!") are grouped and their
    /// probabilities summed, so the confidence is not underestimated when the model spreads it over variants.
    /// </summary>
    public static double? Compute(IReadOnlyList<TokenLogprob> tokens, bool verdict)
    {
        var verdictToken = FindVerdictToken(tokens);
        if (verdictToken is null)
        {
            return null;
        }

        // The chosen token must itself spell the parsed verdict, otherwise we are looking at the wrong token.
        if (ToAnswer(verdictToken.Token) != verdict)
        {
            return null;
        }

        // Make sure the chosen token is counted even if the provider left it out of the alternatives.
        var candidates = verdictToken.TopAlternatives.ToList();
        if (!candidates.Any(c => c.Token == verdictToken.Token))
        {
            candidates.Add(new TokenAlternative(verdictToken.Token, verdictToken.LogProbability));
        }

        var probability = candidates
            .DistinctBy(c => c.Token)
            .Where(c => ToAnswer(c.Token) == verdict)
            .Sum(c => Math.Exp(c.LogProbability));

        return Math.Clamp(probability, 0, 1);
    }

    /// <summary>
    /// Maps a token to the answer it spells: lowercase, letters only, and a prefix of
    /// "true"/"yes" or "false"/"no" (tokenizers can split "true" into "tr" + "ue").
    /// </summary>
    public static bool? ToAnswer(string token)
    {
        var normalized = new string(token.Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray());
        if (normalized.Length == 0)
        {
            return null;
        }

        if (
            "true".StartsWith(normalized, StringComparison.Ordinal)
            || "yes".StartsWith(normalized, StringComparison.Ordinal)
        )
        {
            return true;
        }

        if (
            "false".StartsWith(normalized, StringComparison.Ordinal)
            || "no".StartsWith(normalized, StringComparison.Ordinal)
        )
        {
            return false;
        }

        return null;
    }

    /// <summary>Finds the first token holding a letter after the last <c>"result":</c> in the generated text.</summary>
    private static TokenLogprob? FindVerdictToken(IReadOnlyList<TokenLogprob> tokens)
    {
        var text = string.Concat(tokens.Select(t => t.Token));
        var keyIndex = text.LastIndexOf(ResultKey, StringComparison.Ordinal);
        if (keyIndex < 0)
        {
            return null;
        }

        var colonIndex = text.IndexOf(':', keyIndex + ResultKey.Length);
        if (colonIndex < 0)
        {
            return null;
        }

        var offset = 0;
        foreach (var token in tokens)
        {
            var end = offset + token.Token.Length;
            // The token must end after the colon and carry a letter there (skips ":", " " and similar).
            if (end > colonIndex + 1)
            {
                var start = Math.Max(offset, colonIndex + 1) - offset;
                if (token.Token[start..].Any(char.IsLetter))
                {
                    return token;
                }
            }

            offset = end;
        }

        return null;
    }
}
