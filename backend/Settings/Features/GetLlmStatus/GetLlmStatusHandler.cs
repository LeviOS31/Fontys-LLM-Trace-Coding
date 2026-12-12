using Mediator;
using Microsoft.Extensions.AI;
using OllamaSharp;
using Serilog;
using Settings.Contracts.Features.GetLlmConfig;
using Shared;
using Shared.Interfaces;

namespace Settings.Features.GetLlmStatus;

public class GetLlmStatusHandler : IRequestHandler<GetLlmStatusQuery, Result<GetLlmStatusResponse>>
{
    private static readonly ILogger Logger = Log.ForContext<GetLlmStatusHandler>();
    private static readonly TimeSpan OllamaStatusTimeout = TimeSpan.FromSeconds(10);
    private readonly IMediator _mediator;
    private readonly IChatClientBuilder _chatClientBuilder;

    public GetLlmStatusHandler(IMediator mediator, IChatClientBuilder chatClientBuilder)
    {
        _mediator = mediator;
        _chatClientBuilder = chatClientBuilder;
    }

    public async ValueTask<Result<GetLlmStatusResponse>> Handle(
        GetLlmStatusQuery query,
        CancellationToken cancellationToken
    )
    {
        var chatClientResult = await GetChatClientAsync(query.UserId, cancellationToken);
        if (chatClientResult.IsError)
        {
            Logger.Error("Error getting AI chat client: {Error}", chatClientResult.ErrorCode);
            return chatClientResult.ErrorCode;
        }

        // Ollama: ask the server which models it has, which is instant even on CPU and does not wait
        // behind running judge or axial coding requests. Other providers: send a ping prompt.
        var ollama = chatClientResult.Value.GetService<OllamaApiClient>();
        var isConnected = ollama is not null
            ? await IsOllamaModelAvailableAsync(ollama, cancellationToken)
            : await PingAsync(chatClientResult.Value, cancellationToken);

        var metadata = chatClientResult.Value.GetService<ChatClientMetadata>();
        if (metadata == null)
        {
            return new GetLlmStatusResponse
            {
                ProviderName = null,
                Endpoint = null,
                ModelName = null,
                IsConnected = isConnected,
            };
        }

        return new GetLlmStatusResponse
        {
            ProviderName = metadata.ProviderName,
            Endpoint = metadata.ProviderUri,
            ModelName = metadata.DefaultModelId,
            IsConnected = isConnected,
        };
    }

    private static async Task<bool> PingAsync(IChatClient chatClient, CancellationToken cancellationToken)
    {
        try
        {
            var aiResponse = await chatClient.GetResponseAsync("ping", cancellationToken: cancellationToken);
            Logger.Information("Received response from AI chat client: {Response}", aiResponse);
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error pinging AI chat client");
            return false;
        }
    }

    private static async Task<bool> IsOllamaModelAvailableAsync(
        OllamaApiClient ollama,
        CancellationToken cancellationToken
    )
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(OllamaStatusTimeout);
        try
        {
            var models = (await ollama.ListLocalModelsAsync(timeout.Token)).Select(m => m.Name).ToList();
            if (models.Any(name => IsSameModel(name, ollama.SelectedModel)))
            {
                return true;
            }

            Logger.Warning(
                "Ollama server at {Endpoint} is reachable, but model {Model} is not installed. Installed models: {Models}",
                ollama.Uri,
                ollama.SelectedModel,
                string.Join(", ", models)
            );
            return false;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            Logger.Error(ex, "Could not reach the Ollama server at {Endpoint}", ollama.Uri);
            return false;
        }
    }

    // "qwen3.5" and "qwen3.5:latest" are the same model.
    private static bool IsSameModel(string? installed, string model) =>
        string.Equals(installed, model, StringComparison.OrdinalIgnoreCase)
        || string.Equals(installed, $"{model}:latest", StringComparison.OrdinalIgnoreCase);

    private async Task<Result<IChatClient>> GetChatClientAsync(Guid userId, CancellationToken cancellationToken)
    {
        var llmConfigResult = await _mediator.Send(new GetLlmConfigQuery { UserId = userId }, cancellationToken);
        if (llmConfigResult.IsError)
        {
            return llmConfigResult.ErrorCode;
        }

        return _chatClientBuilder
            .WithProvider(llmConfigResult.Value.ProviderName)
            .WithEndpoint(llmConfigResult.Value.Endpoint)
            .WithModel(llmConfigResult.Value.ModelName)
            .WithApiKey(llmConfigResult.Value.ApiKey)
            .Build();
    }
}
