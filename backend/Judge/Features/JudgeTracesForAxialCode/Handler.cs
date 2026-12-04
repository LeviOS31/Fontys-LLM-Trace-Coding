using Judge.Data;
using Judge.Data.Models;
using JudgeTemplates.Contracts.Features.InternalGetJudgeTemplates;
using Mediator;
using Microsoft.Extensions.AI;
using Projects.Contracts.Features.GetOutputSafetyReviewEnabled;
using RawLLMOutputs.Contracts.Features.GetRawLLMOutput;
using RawLLMOutputs.Contracts.Features.GetRawLLMOutputs;
using Serilog;
using Settings.Contracts.Features.GetLlmConfig;
using Shared;
using Shared.Interfaces;
using Shared.Models;
using Shared.Services;
using System.Text.Json;
using System.Text.Json.Serialization;
using Traces.Contracts.Features.InternalGetTraceTranscripts;

namespace Judge.Features.JudgeTracesForAxialCode;

public class JudgeTracesForAxialCodeHandler
    : IRequestHandler<JudgeTracesForAxialCodeRequest, Result<JudgeTracesForAxialCodeResponse>>
{
    private static readonly ILogger Logger = Log.ForContext<JudgeTracesForAxialCodeHandler>();

    private static readonly JsonSerializerOptions LlmJsonOptions = new() { PropertyNameCaseInsensitive = true };

    private const string OutputFormatInstruction = """

        Finish your response with exactly one JSON object and nothing after it:
        {"reasoning": "<your non-empty explanation of the verdict>", "result": true or false}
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

        var safetyReviewEnabledResult = await _mediator.Send(
            new GetOutputSafetyReviewEnabledQuery
            {
                ProjectId = request.ProjectId,
                UserId = request.UserId,
            },
            cancellationToken
        );
        if (safetyReviewEnabledResult.IsError)
        {
            return safetyReviewEnabledResult.ErrorCode!.Value;
        }

        var inputProblems = JudgeRunValidator.CheckInputs(
            request.JudgeTemplateIds, //.Append(Guid.NewGuid()) to test the validator
            templateResult.Value.JudgeTemplates.Select(t => t.JudgeTemplateId),
            request.RawLLMOutputIds ?? [],
            rawDataToJudgeList,
            tracesToJudge
        );
        if (inputProblems.Count > 0)
        {
            Logger.Warning("Judge run rejected: {Problems}", inputProblems);
            return ErrorCode.InvalidRequest;
        }

        // 4. Judge each trace
        var resultsformatted = new List<List<TraceJudgeResultViewModel>>();
        foreach (var judge in templateResult.Value.JudgeTemplates)
        {
            var results = new List<TraceJudgeResultViewModel>();
            foreach (var trace in tracesToJudge)
            {
                var result = await JudgeSingleTraceAsync(
                    request.UserId,
                    judge.Content,
                    trace.Transcript,
                    safetyReviewEnabledResult.Value,
                    cancellationToken
                );
                results.Add(
                    new TraceJudgeResultViewModel
                    {
                        TraceId = trace.TraceId,
                        JudgeTemplateId = judge.JudgeTemplateId,
                        Status = result.IsError ? "Error" : "Success",
                        Verdict = result.IsError ? null : (result.Value.Result ? "True" : "False"),
                        Reasoning = result.IsError ? null : result.Value.Reasoning,
                        Error = result.IsError ? result.ErrorCode!.Value.ToString() : null,
                        JudgingTrace = true,
                        SafetyReview = result.IsError ? null : result.Value.SafetyReview,
                    }
                );
            }


            foreach (var rawdata in rawDataToJudgeList)
            {
                var result = await JudgeSingleTraceAsync(
                    request.UserId,
                    judge.Content,
                    rawdata.Output,
                    safetyReviewEnabledResult.Value,
                    cancellationToken
                );

                results.Add(
                    new TraceJudgeResultViewModel
                    {
                        TraceId = rawdata.RawLLMOutputId,
                        JudgeTemplateId = judge.JudgeTemplateId,
                        Status = result.IsError ? "Error" : "Success",
                        Verdict = result.IsError ? null : (result.Value.Result ? "True" : "False"),
                        Reasoning = result.IsError ? null : result.Value.Reasoning,
                        Error = result.IsError ? result.ErrorCode!.Value.ToString() : null,
                        JudgingTrace = false,
                        SafetyReview = result.IsError ? null : result.Value.SafetyReview,
                    }
                );
            }

            var expectedIds = tracesToJudge
                .Select(t => t.TraceId)
                .Concat(rawDataToJudgeList.Select(r => r.RawLLMOutputId))
                .ToList();
            var resultProblems = JudgeRunValidator.CheckResults(results, judge.JudgeTemplateId, expectedIds);
            if (resultProblems.Count > 0)
            {
                Logger.Error("Judge output failed validation: {Problems}", resultProblems);
                return ErrorCode.InvalidRequest;
            }

            resultsformatted.Add(results);
        }

        // 5. Persist the run
        JudgeCollection judgeCollection = new JudgeCollection
        {
            JudgeCollectionId = Guid.NewGuid(),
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
        public OutputSafetyReview? SafetyReview { get; init; }
    }

    private sealed record JudgeResultJson
    {
        [JsonPropertyName("reasoning")]
        public required string Reasoning { get; init; }

        [JsonPropertyName("result")]
        public required bool Result { get; init; }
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

    private async Task<Result<JudgeVerdict>> JudgeSingleTraceAsync(
        Guid userId,
        string judgeInstructions,
        string traceContent,
        bool safetyReviewEnabled,
        CancellationToken cancellationToken
    )
    {
        var chatClientResult = await GetChatClientAsync(userId, cancellationToken);
        if (chatClientResult.IsError)
        {
            return chatClientResult.ErrorCode;
        }

        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, $"{judgeInstructions}\n\nTrace to evaluate:\n{traceContent}\n{OutputFormatInstruction}"),
        };

        // Constrains the model to {"reasoning": string, "result": bool}, both required.
        var options = new ChatOptions
        {
            ResponseFormat = ChatResponseFormat.ForJsonSchema<JudgeResultJson>(LlmJsonOptions),
        };

        string responseText;
        try
        {
            var response = await chatClientResult.Value.GetResponseAsync(messages, options, cancellationToken);
            responseText = response.Text;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error calling judge LLM");
            return ErrorCode.LlmError;
        }

        try
        {
            var verdict = ParseJudgeResponse(responseText);
            var safetyReview = safetyReviewEnabled
                ? await LlmOutputSafetyReviewer.ReviewAsync(
                    chatClientResult.Value,
                    verdict.Reasoning,
                    cancellationToken
                )
                : null;
            return verdict with { SafetyReview = safetyReview };
        }
        catch (JsonException ex)
        {
            Logger.Error(ex, "Failed to parse judge LLM response: {Response}", responseText);
            return ErrorCode.LlmError;
        }
    }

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