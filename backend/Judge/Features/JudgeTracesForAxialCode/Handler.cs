using Judge.Data;
using Judge.Data.Models;
using JudgeTemplates.Contracts.Features.InternalGetJudgeTemplates;
using Mediator;
using Microsoft.Extensions.AI;
using RawLLMOutputs.Contracts.Features.GetRawLLMOutput;
using RawLLMOutputs.Contracts.Features.GetRawLLMOutputs;
using Serilog;
using Settings.Contracts.Features.GetLlmConfig;
using Shared;
using Shared.Interfaces;
using Shared.Llm;
using System.ClientModel;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OllamaSharp;
using OllamaSharp.Models;
using ChatCompletion = OpenAI.Chat.ChatCompletion;
using ChatCompletionOptions = OpenAI.Chat.ChatCompletionOptions;
using Traces.Contracts.Features.InternalGetTraceTranscripts;

namespace Judge.Features.JudgeTracesForAxialCode;

public class JudgeTracesForAxialCodeHandler
    : IRequestHandler<JudgeTracesForAxialCodeRequest, Result<JudgeTracesForAxialCodeResponse>>
{
    private static readonly ILogger Logger = Log.ForContext<JudgeTracesForAxialCodeHandler>();

    private static readonly JsonSerializerOptions LlmJsonOptions = new() { PropertyNameCaseInsensitive = true };

    // Low but not zero: verdicts stay stable without making the model fully deterministic.
    private const float JudgeTemperature = 0.1f;

    private const string OutputFormatInstruction = """

        Respond with exactly one JSON object and nothing after it, giving the verdict first:
        {"result": true or false, "reasoning": "<your non-empty explanation of the verdict>"}
        """;

    private readonly JudgeDbContext _dbContext;
    private readonly IMediator _mediator;
    private readonly IChatClientBuilder _chatClientBuilder;

    public JudgeTracesForAxialCodeHandler(
        JudgeDbContext dbContext,
        IMediator mediator,
        IChatClientBuilder chatClientBuilder
    )
    {
        _dbContext = dbContext;
        _mediator = mediator;
        _chatClientBuilder = chatClientBuilder;
    }

    public async ValueTask<Result<JudgeTracesForAxialCodeResponse>> Handle(
        JudgeTracesForAxialCodeRequest request,
        CancellationToken cancellationToken
    )
    {
        // 2. Judge template content
        var templateResult = await _mediator.Send(
            new InternalGetJudgeTemplatesRequest
            {
                ProjectId = request.ProjectId,
                ProjectVersionId = request.ProjectVersionId,
                judgeIds = request.JudgeTemplateIds,
                UserId = request.UserId,
            },
            cancellationToken
        );
        if (templateResult.IsError)
        {
            return templateResult.ErrorCode!.Value;
        }

        // 3. Trace transcripts & Raw LLM outputs
        var transcriptsResult = await _mediator.Send(
            new InternalGetTraceTranscriptsRequest
            {
                ProjectId = request.ProjectId,
                ProjectVersionId = request.ProjectVersionId,
                UserId = request.UserId,
                TraceCollectionId = request.TraceCollectionId,
                TraceCollectionIds = request.TraceCollectionIds,
                TraceId = request.TraceId,
            },
            cancellationToken
        );
        if (transcriptsResult.IsError)
        {
            return transcriptsResult.ErrorCode!.Value;
        }

        var transcripts = transcriptsResult.Value.Transcripts;

        var tracesToJudge = request.TraceId.HasValue
            ? transcripts.Where(t => t.TraceId == request.TraceId.Value).ToList()
            : request.TraceCollectionId.HasValue || request.TraceCollectionIds is { Length: > 0 }
                ? transcripts
                : new List<TraceTranscriptViewModel>();

        var rawDataToJudgeList = new List<GetRawLLMOutputResponse>();

        if (request.RawLLMOutputIds != null && request.RawLLMOutputIds.Length > 0)
        {
            var rawDataToJudge = await _mediator.Send(
                new GetRawLLMOutputsRequest
                {
                    RawLLMOutputIds = request.RawLLMOutputIds,
                },
                cancellationToken
            );

            if (rawDataToJudge.IsError)
            {
                return rawDataToJudge.ErrorCode!.Value;
            }

            rawDataToJudgeList = rawDataToJudge.Value.RawLLMOutputs;
        }

        if (tracesToJudge.Count() < 1 && rawDataToJudgeList.Count() < 1)
        {
            return ErrorCode.EntityNotFound;
        }

        // 4. Judge each trace
        var resultsformatted = new List<List<TraceJudgeResultViewModel>>();
        foreach (var judge in templateResult.Value.JudgeTemplates)
        {
            var results = new List<TraceJudgeResultViewModel>();
            foreach (var trace in tracesToJudge)
            {
                var result = await JudgeItemAsync(
                    request.UserId,
                    judge.Content,
                    trace.Transcript,
                    request.CheckConsistency,
                    cancellationToken
                );
                results.Add(
                    result with
                    {
                        TraceId = trace.TraceId,
                        JudgeTemplateId = judge.JudgeTemplateId,
                        JudgingTrace = true,
                    }
                );
            }

            foreach (var rawdata in rawDataToJudgeList)
            {
                var result = await JudgeItemAsync(
                    request.UserId,
                    judge.Content,
                    rawdata.Output,
                    request.CheckConsistency,
                    cancellationToken
                );
                results.Add(
                    result with
                    {
                        TraceId = rawdata.RawLLMOutputId,
                        JudgeTemplateId = judge.JudgeTemplateId,
                        JudgingTrace = false,
                    }
                );
            }

            resultsformatted.Add(results);
        }

        // 5. Persist the run
        JudgeCollection judgeCollection = new JudgeCollection
        {
            JudgeCollectionId = new Guid(),
            ProjectVersionId = request.ProjectVersionId,
            CreatedAt = DateTime.UtcNow,
            Name = $"Judge Collection {DateTime.UtcNow}",
            IsEvaluation = request.IsEvaluation,
        };

        try
        {
            _dbContext.JudgeCollections.Add(judgeCollection);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error saving judge collection");
            return ErrorCode.DatabaseError;
        }

        foreach (var judgeresults in resultsformatted)
        {
            var judgeRun = new JudgeRun
            {
                JudgeRunId = Guid.NewGuid(),
                JudgeCollectionId = judgeCollection.JudgeCollectionId,
                ResultsJson = JsonSerializer.Serialize(judgeresults),
                CreatedAt = DateTimeOffset.UtcNow,
                TotalCount = judgeresults.Count,
                TrueCount = judgeresults.Count(r => r.Status == "Success" && r.Verdict == "True"),
                FalseCount = judgeresults.Count(r => r.Status == "Success" && r.Verdict == "False"),
                FailedCount = judgeresults.Count(r => r.Status == "Error"),
            };

            judgeCollection.judgeRuns.Add(judgeRun);

            try
            {
                _dbContext.JudgeRuns.Add(judgeRun);
                
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error saving judge run");
                return ErrorCode.DatabaseError;
            }
        }

        return new JudgeTracesForAxialCodeResponse { JudgeCollectionId = judgeCollection.JudgeCollectionId, Results = resultsformatted };
    }

    private sealed record JudgeVerdict
    {
        public required bool Result { get; init; }
        public required string Reasoning { get; init; }

        /// <summary>Probability (0-1) of the chosen verdict, or null when the provider gave no log probabilities.</summary>
        public double? Confidence { get; init; }
    }

    // The verdict comes before the reasoning, so its token probability (the confidence) reflects the model's
    // own doubt. Generated after the reasoning, the verdict just follows from it and is always ~100% likely.
    // The JSON schema keeps this property order.
    private sealed record JudgeResultJson
    {
        [JsonPropertyName("result")]
        public required bool Result { get; init; }

        [JsonPropertyName("reasoning")]
        public required string Reasoning { get; init; }
    }

    private static JudgeVerdict ParseJudgeResponse(string responseText)
    {
        var jsonEnd = responseText.LastIndexOf('}');
        if (jsonEnd < 0)
        {
            throw new JsonException("No JSON object found in judge response.");
        }

        // A '{' inside the reasoning text makes the slice invalid JSON, so walk back
        // over '{' positions until one deserializes into a complete object.
        JudgeResultJson? parsed = null;
        for (
            var i = responseText.LastIndexOf('{', jsonEnd);
            i >= 0;
            i = i == 0 ? -1 : responseText.LastIndexOf('{', i - 1)
        )
        {
            try
            {
                parsed = JsonSerializer.Deserialize<JudgeResultJson>(
                    responseText[i..(jsonEnd + 1)],
                    LlmJsonOptions
                );
                if (parsed is not null)
                {
                    break;
                }
            }
            catch (JsonException)
            {
                // Missing required property or invalid JSON: try an earlier '{'.
            }
        }

        if (parsed is null)
        {
            throw new JsonException("No valid JSON object with reasoning and result found in judge response.");
        }

        if (string.IsNullOrWhiteSpace(parsed.Reasoning))
        {
            throw new JsonException("Judge response contained no reasoning.");
        }

        return new JudgeVerdict { Result = parsed.Result, Reasoning = parsed.Reasoning.Trim() };
    }

    /// <summary>
    /// Judges one trace or raw output, once, or <see cref="JudgeConsistency.Repetitions"/> times when
    /// <paramref name="checkConsistency"/> is set. TraceId, JudgeTemplateId and JudgingTrace are set by the caller.
    /// </summary>
    private async Task<TraceJudgeResultViewModel> JudgeItemAsync(
        Guid userId,
        string judgeInstructions,
        string content,
        bool checkConsistency,
        CancellationToken cancellationToken
    )
    {
        var chatClientResult = await GetChatClientAsync(userId, cancellationToken);
        if (chatClientResult.IsError)
        {
            return FailedResult(chatClientResult.ErrorCode!.Value);
        }

        var chatClient = chatClientResult.Value;
        var prompt = $"{judgeInstructions}\n\nTrace to evaluate:\n{content}\n{OutputFormatInstruction}";

        if (!checkConsistency)
        {
            var result = await JudgeOnceAsync(chatClient, prompt, JudgeTemperature, cancellationToken);
            return result.IsError ? FailedResult(result.ErrorCode!.Value) : SucceededResult(result.Value);
        }

        // The repetitions are started together; the LLM request limit decides how many run at once.
        // They use the model's default temperature: with the low judging temperature every repetition would
        // give the same answer, and the consistency score would always be 100.
        var repetitions = await Task.WhenAll(
            Enumerable
                .Range(0, JudgeConsistency.Repetitions)
                .Select(_ => JudgeOnceAsync(chatClient, prompt, temperature: null, cancellationToken))
        );
        var repetitionViewModels = repetitions.Select(ToRepetitionViewModel).ToList();

        var summary = JudgeConsistency.Summarise(
            repetitions.Select(r => r.IsError ? (bool?)null : r.Value.Result).ToList()
        );
        if (summary is null)
        {
            return FailedResult(repetitions[0].ErrorCode!.Value) with { Repetitions = repetitionViewModels };
        }

        var agreeing = repetitions.Where(r => !r.IsError && r.Value.Result == summary.Verdict).Select(r => r.Value).ToList();
        var confidences = agreeing.Where(v => v.Confidence is not null).Select(v => v.Confidence!.Value).ToList();

        return SucceededResult(agreeing[0]) with
        {
            Confidence = confidences.Count == 0 ? null : confidences.Average(),
            Consistency = summary.Score,
            IsTie = summary.IsTie,
            Repetitions = repetitionViewModels,
        };
    }

    private static TraceJudgeResultViewModel SucceededResult(JudgeVerdict verdict) =>
        new()
        {
            TraceId = Guid.Empty,
            JudgeTemplateId = Guid.Empty,
            Status = "Success",
            Verdict = verdict.Result ? "True" : "False",
            Reasoning = verdict.Reasoning,
            Confidence = verdict.Confidence,
        };

    private static TraceJudgeResultViewModel FailedResult(ErrorCode error) =>
        new()
        {
            TraceId = Guid.Empty,
            JudgeTemplateId = Guid.Empty,
            Status = "Error",
            Error = error.ToString(),
        };

    private static JudgeRepetitionViewModel ToRepetitionViewModel(Result<JudgeVerdict> result) =>
        result.IsError
            ? new JudgeRepetitionViewModel { Status = "Error", Error = result.ErrorCode!.Value.ToString() }
            : new JudgeRepetitionViewModel
            {
                Status = "Success",
                Verdict = result.Value.Result ? "True" : "False",
                Reasoning = result.Value.Reasoning,
                Confidence = result.Value.Confidence,
            };

    /// <param name="temperature">Sampling temperature; null keeps the model's default.</param>
    private static async Task<Result<JudgeVerdict>> JudgeOnceAsync(
        IChatClient chatClient,
        string prompt,
        float? temperature,
        CancellationToken cancellationToken
    )
    {
        string? responseText = null;
        IReadOnlyList<TokenLogprob>? tokens = null;

        // First ask for token log probabilities, used to compute the judge's confidence in its verdict.
        // Ollama only returns them from its generate API, so that call goes to the native client, still
        // under the shared request limit and timeout when the client is guarded.
        try
        {
            var ollama = chatClient.GetService<OllamaApiClient>();
            var guard = chatClient.GetService<OllamaGuardedChatClient>();
            (responseText, tokens) = ollama is null
                ? await ChatWithLogprobsAsync(chatClient, prompt, temperature, cancellationToken)
                : guard is null
                    ? await GenerateWithLogprobsAsync(ollama, prompt, temperature, cancellationToken)
                    : await guard.RunAsync(
                        token => GenerateWithLogprobsAsync(ollama, prompt, temperature, token),
                        cancellationToken
                    );
        }
        catch (Exception ex) when (IsRejectedRequest(ex))
        {
            // The provider or model does not accept log probability options: judge without confidence.
            Logger.Warning(ex, "Judge LLM rejected the log probability request; judging without confidence");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.Error(ex, "Error calling judge LLM");
            return LlmErrors.ToErrorCode(ex);
        }

        if (responseText is null)
        {
            try
            {
                var response = await chatClient.GetResponseAsync(
                    [new ChatMessage(ChatRole.User, prompt)],
                    CreateChatOptions(temperature),
                    cancellationToken
                );
                responseText = response.Text;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error calling judge LLM");
                return LlmErrors.ToErrorCode(ex);
            }
        }

        try
        {
            var verdict = ParseJudgeResponse(responseText);
            var confidence = tokens is { Count: > 0 } ? VerdictConfidence.Compute(tokens, verdict.Result) : null;
            if (tokens is { Count: > 0 } && confidence is null)
            {
                Logger.Warning("Could not locate the verdict token in the judge's log probabilities");
            }

            return verdict with { Confidence = confidence };
        }
        catch (JsonException ex)
        {
            Logger.Error(ex, "Failed to parse judge LLM response: {Response}", responseText);
            return ErrorCode.LlmError;
        }
    }

    // Constrains the model to {"result": bool, "reasoning": string}, both required, in that order.
    private static ChatOptions CreateChatOptions(float? temperature) =>
        new()
        {
            ResponseFormat = ChatResponseFormat.ForJsonSchema<JudgeResultJson>(LlmJsonOptions),
            Temperature = temperature,
        };

    /// <summary>OpenAI-compatible providers accept log probability options on a normal chat call.</summary>
    private static async Task<(string Text, IReadOnlyList<TokenLogprob>? Tokens)> ChatWithLogprobsAsync(
        IChatClient chatClient,
        string prompt,
        float? temperature,
        CancellationToken cancellationToken
    )
    {
        var options = CreateChatOptions(temperature);
        options.RawRepresentationFactory = _ => new ChatCompletionOptions
        {
            IncludeLogProbabilities = true,
            TopLogProbabilityCount = VerdictConfidence.TopAlternativeCount,
        };

        var response = await chatClient.GetResponseAsync(
            [new ChatMessage(ChatRole.User, prompt)],
            options,
            cancellationToken
        );
        var tokens = response.RawRepresentation is ChatCompletion completion
            ? LogprobAdapters.FromOpenAi(completion)
            : null;
        return (response.Text, tokens);
    }

    /// <summary>
    /// OllamaSharp only exposes log probabilities on the generate API, so Ollama is called through it
    /// with the same single prompt and JSON schema as the chat call.
    /// </summary>
    private static async Task<(string Text, IReadOnlyList<TokenLogprob>? Tokens)> GenerateWithLogprobsAsync(
        OllamaApiClient ollama,
        string prompt,
        float? temperature,
        CancellationToken cancellationToken
    )
    {
        var request = new GenerateRequest
        {
            Model = ollama.SelectedModel,
            Prompt = prompt,
            Format = ((ChatResponseFormatJson)CreateChatOptions(temperature).ResponseFormat!).Schema,
            Logprobs = true,
            TopLogprobs = VerdictConfidence.TopAlternativeCount,
            Options = temperature is null ? null : new RequestOptions { Temperature = temperature },
        };

        var text = new StringBuilder();
        var logprobs = new List<OllamaSharp.Models.Logprob>();
        await foreach (var chunk in ollama.GenerateAsync(request, cancellationToken))
        {
            if (chunk is null)
            {
                continue;
            }

            text.Append(chunk.Response);
            if (chunk.Logprobs is not null)
            {
                logprobs.AddRange(chunk.Logprobs);
            }
        }

        return (text.ToString(), logprobs.Count > 0 ? LogprobAdapters.FromOllama(logprobs) : null);
    }

    /// <summary>
    /// True when the provider refused the request itself (e.g. unsupported log probability options).
    /// The guarded Ollama client wraps the original error in an <see cref="LlmException"/>.
    /// </summary>
    private static bool IsRejectedRequest(Exception ex) =>
        (ex is LlmException { InnerException: { } inner } ? inner : ex) switch
        {
            ClientResultException { Status: 400 or 422 } => true,
            HttpRequestException { StatusCode: HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity } => true,
            _ => false,
        };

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