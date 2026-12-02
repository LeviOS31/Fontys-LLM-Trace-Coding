using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Shared.Llm;

/// <summary>
/// Adds the configured <c>think</c> flag and context window (<c>options.num_ctx</c>) to Ollama chat and generate
/// requests that do not set them already. Done on the HTTP body so it applies to every Ollama call, whichever
/// OllamaSharp API made it.
/// </summary>
public sealed class OllamaRequestDefaultsHandler(OllamaSettings settings) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        if (HasDefaults && request.Method == HttpMethod.Post && request.Content is not null && IsInference(request))
        {
            var body = await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (TryApplyDefaults(body, out var updated))
            {
                request.Content = new StringContent(updated, Encoding.UTF8, "application/json");
            }
        }

        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private bool HasDefaults => settings.Think is not null || settings.ContextLength is not null;

    private static bool IsInference(HttpRequestMessage request)
    {
        var path = request.RequestUri?.AbsolutePath.TrimEnd('/') ?? string.Empty;
        return path.EndsWith("/api/chat", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/api/generate", StringComparison.OrdinalIgnoreCase);
    }

    private bool TryApplyDefaults(string body, out string updated)
    {
        updated = body;
        JsonObject? json;
        try
        {
            json = JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        {
            return false;
        }

        if (json is null)
        {
            return false;
        }

        if (settings.Think is { } think && json["think"] is null)
        {
            json["think"] = think;
        }

        if (settings.ContextLength is { } contextLength)
        {
            var options = json["options"] as JsonObject ?? new JsonObject();
            if (options["num_ctx"] is null)
            {
                options["num_ctx"] = contextLength;
            }

            json["options"] = options;
        }

        updated = json.ToJsonString();
        return true;
    }
}
