using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using OllamaSharp.Models.Exceptions;
using Serilog;

namespace Shared.Llm;

/// <summary>
/// Wraps the Ollama chat client so that every request
/// <list type="bullet">
/// <item>waits for a free slot (<see cref="OllamaSettings.MaxConcurrentRequests"/>), so a CPU-only server is not overloaded;</item>
/// <item>gets <see cref="OllamaSettings.Timeout"/> to finish once it is sent;</item>
/// <item>fails with an <see cref="LlmException"/> naming the cause: server unreachable, timeout, or model missing.</item>
/// </list>
/// </summary>
public sealed class OllamaGuardedChatClient(
    IChatClient innerClient,
    OllamaSettings settings,
    OllamaRequestLimiter limiter,
    HttpClient? httpClient = null
) : DelegatingChatClient(innerClient)
{
    private static readonly ILogger Logger = Log.ForContext<OllamaGuardedChatClient>();

    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default
    ) => RunAsync(token => base.GetResponseAsync(messages, options, token), cancellationToken);

    /// <summary>
    /// Lets the model continue its own, unfinished answer and returns the candidates for the next token only.
    /// The conversation ends with an assistant message (<paramref name="assistantPrefix"/>), which Ollama's
    /// <c>/api/chat</c> continues instead of starting a new reply. Generation is greedy (temperature 0) and stops
    /// after one token. Runs under the same request slot, timeout and error handling as chat requests.
    /// </summary>
    /// <remarks>Called directly over HTTP because OllamaSharp's chat request has no log probability options.</remarks>
    public Task<OllamaContinuation> ContinueAssistantAsync(
        string userPrompt,
        string assistantPrefix,
        int topLogprobs,
        CancellationToken cancellationToken
    )
    {
        if (httpClient is null)
        {
            throw new InvalidOperationException("This Ollama client was created without an HTTP client.");
        }

        var model = (GetService(typeof(ChatClientMetadata)) as ChatClientMetadata)?.DefaultModelId;
        return RunAsync(
            async token =>
            {
                var body = new JsonObject
                {
                    ["model"] = model,
                    ["stream"] = false,
                    ["logprobs"] = true,
                    ["top_logprobs"] = topLogprobs,
                    ["messages"] = new JsonArray(
                        new JsonObject { ["role"] = "user", ["content"] = userPrompt },
                        new JsonObject { ["role"] = "assistant", ["content"] = assistantPrefix }
                    ),
                    ["options"] = new JsonObject { ["temperature"] = 0, ["num_predict"] = 1 },
                };
                using var response = await httpClient
                    .PostAsync(
                        "api/chat",
                        new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
                        token
                    )
                    .ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                var json = JsonNode.Parse(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false));
                return OllamaContinuation.FromChatResponse(json);
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Runs a call made directly on the native Ollama client (for example <c>/api/generate</c>, which returns
    /// token log probabilities) with the same request slot, timeout and error handling as chat requests.
    /// </summary>
    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken)
    {
        using var slot = await WaitForSlotAsync(cancellationToken).ConfigureAwait(false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(settings.Timeout);

        try
        {
            return await call(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not LlmException && !cancellationToken.IsCancellationRequested)
        {
            throw Translate(ex, timeout.IsCancellationRequested);
        }
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        using var slot = await WaitForSlotAsync(cancellationToken).ConfigureAwait(false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(settings.Timeout);

        await using var updates = base.GetStreamingResponseAsync(messages, options, timeout.Token)
            .GetAsyncEnumerator(timeout.Token);
        while (true)
        {
            bool hasNext;
            try
            {
                hasNext = await updates.MoveNextAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not LlmException && !cancellationToken.IsCancellationRequested)
            {
                throw Translate(ex, timeout.IsCancellationRequested);
            }

            if (!hasNext)
            {
                yield break;
            }

            yield return updates.Current;
        }
    }

    private async Task<IDisposable> WaitForSlotAsync(CancellationToken cancellationToken)
    {
        if (limiter.IsBusy)
        {
            Logger.Information(
                "All {MaxConcurrentRequests} Ollama request slot(s) are busy; waiting for a free one",
                settings.MaxConcurrentRequests
            );
        }

        return await limiter.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private LlmException Translate(Exception ex, bool timedOut)
    {
        var metadata = GetService(typeof(ChatClientMetadata)) as ChatClientMetadata;
        var endpoint = metadata?.ProviderUri?.ToString() ?? "the configured endpoint";
        var model = metadata?.DefaultModelId ?? "the configured model";

        if (timedOut || IsTimeout(ex))
        {
            Logger.Error(
                ex,
                "Ollama request to {Endpoint} did not finish within {TimeoutSeconds} seconds",
                endpoint,
                settings.Timeout.TotalSeconds
            );
            return new LlmException(
                ErrorCode.LlmTimeout,
                $"The LLM did not answer within {settings.Timeout.TotalSeconds} seconds.",
                ex
            );
        }

        if (IsModelMissing(ex))
        {
            Logger.Error(ex, "Model {Model} is not available on the Ollama server at {Endpoint}", model, endpoint);
            return new LlmException(
                ErrorCode.LlmModelNotFound,
                $"Model '{model}' is not available on the LLM server. Pull it with 'ollama pull {model}'.",
                ex
            );
        }

        if (IsConnectionFailure(ex))
        {
            Logger.Error(ex, "Could not connect to the Ollama server at {Endpoint}", endpoint);
            return new LlmException(
                ErrorCode.LlmUnavailable,
                $"Could not connect to the LLM server at {endpoint}. Check that the server (or SSH tunnel) is running.",
                ex
            );
        }

        Logger.Error(ex, "Ollama request to {Endpoint} failed", endpoint);
        return new LlmException(ErrorCode.LlmError, "The LLM request failed.", ex);
    }

    // Our own deadline, or HttpClient's own timeout (a TaskCanceledException wrapping a TimeoutException).
    private static bool IsTimeout(Exception ex) =>
        ex is TimeoutException || ex is TaskCanceledException { InnerException: TimeoutException };

    private static bool IsModelMissing(Exception ex) =>
        ex is HttpRequestException { StatusCode: HttpStatusCode.NotFound }
        || (
            ex is OllamaException or ResponseError
            && ex.Message.Contains("not found", StringComparison.OrdinalIgnoreCase)
        );

    // No HTTP response at all: refused connection, closed tunnel, unknown host.
    private static bool IsConnectionFailure(Exception ex) =>
        ex is HttpRequestException { StatusCode: null }
        || ex is SocketException
        || ex.InnerException is SocketException;
}
