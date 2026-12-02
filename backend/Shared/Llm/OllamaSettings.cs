using Microsoft.Extensions.Configuration;

namespace Shared.Llm;

/// <summary>
/// Limits and request defaults for calls to an Ollama server, read from the <c>AI:Ollama</c> configuration
/// section (environment variables <c>AI__Ollama__*</c>). The endpoint and model are stored per user in the
/// LLM settings; these values apply to every Ollama request regardless of that choice.
/// </summary>
public sealed record OllamaSettings
{
    public const string SectionName = "AI:Ollama";

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(600);
    public const int DefaultMaxConcurrentRequests = 1;

    /// <summary>How long one LLM request may take once it is sent; time spent waiting for a free slot is not counted.</summary>
    public TimeSpan Timeout { get; init; } = DefaultTimeout;

    /// <summary>How many LLM requests may run on the Ollama server at the same time; extra requests wait their turn.</summary>
    public int MaxConcurrentRequests { get; init; } = DefaultMaxConcurrentRequests;

    /// <summary>Context window (<c>num_ctx</c>) sent with every request; null keeps the server's default.</summary>
    public int? ContextLength { get; init; }

    /// <summary>Whether reasoning models may think before answering (<c>think</c>); null keeps the model's default.</summary>
    public bool? Think { get; init; }

    public static OllamaSettings FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);

        // TimeoutSeconds replaces the older TimeoutMinutes setting, which is still honoured when it is the only one set.
        var timeoutSeconds = section.GetValue<int?>("TimeoutSeconds");
        var timeoutMinutes = section.GetValue<int?>("TimeoutMinutes");
        var timeout =
            timeoutSeconds is > 0 ? TimeSpan.FromSeconds(timeoutSeconds.Value)
            : timeoutMinutes is > 0 ? TimeSpan.FromMinutes(timeoutMinutes.Value)
            : DefaultTimeout;

        var contextLength = section.GetValue<int?>("ContextLength");

        return new OllamaSettings
        {
            Timeout = timeout,
            MaxConcurrentRequests = Math.Max(
                1,
                section.GetValue("MaxConcurrentRequests", DefaultMaxConcurrentRequests)
            ),
            ContextLength = contextLength is > 0 ? contextLength : null,
            Think = section.GetValue<bool?>("Think"),
        };
    }
}
