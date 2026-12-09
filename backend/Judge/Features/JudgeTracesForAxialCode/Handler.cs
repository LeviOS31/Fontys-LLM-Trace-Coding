using Judge.Data;
using Judge.Data.Models;
using JudgeTemplates.Contracts.Features.InternalGetJudgeTemplates;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Projects.Contracts.Features.GetOutputSafetyReviewEnabled;
using RawLLMOutputs.Contracts.Features.GetRawLLMOutput;
using RawLLMOutputs.Contracts.Features.GetRawLLMOutputs;
using Serilog;
using Settings.Contracts.Features.GetLlmConfig;
using Shared;
using Shared.Interfaces;
using Shared.Llm;
using System.ClientModel;
using System.Diagnostics;
using System.Net;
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

    // Constrains the model to {"reasoning": string, "result": bool}, both required, in that order. Built once:
    // building it locks LlmJsonOptions, which fails when parallel runs build it at the same moment.
    private static readonly ChatResponseFormat JudgeResponseFormat = ChatResponseFormat.ForJsonSchema<JudgeResultJson>(
        LlmJsonOptions
    );

    private const string OutputFormatInstruction = """

        Finish your response with exactly one JSON object and nothing after it:
        {"reasoning": "<your non-empty explanation of the verdict>", "result": true or false}
        """;

    private readonly JudgeDbContext _dbContext;
    private readonly IMediator _mediator;
    private readonly IChatClientBuilder _chatClientBuilder;
    private readonly JudgeMetricsSettings _settings;

    public JudgeTracesForAxialCodeHandler(
        JudgeDbContext dbContext,
        IMediator mediator,
        IChatClientBuilder chatClientBuilder,
        JudgeMetricsSettings? metricsSettings = null
    )
    {
        _dbContext = dbContext;
        _mediator = mediator;
        _chatClientBuilder = chatClientBuilder;
        _settings = metricsSettings ?? new JudgeMetricsSettings();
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
                TraceIds = request.TraceIds,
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
            : request.TraceIds is { Length: > 0 }
                ? transcripts.Where(t => request.TraceIds.Contains(t.TraceId)).ToList()
                : request.TraceCollectionId.HasValue || request.TraceCollectionIds is { Length: > 0 }
                ? transcripts
                : new List<TraceTranscriptViewModel>();

        if (
            request.TraceIds is { Length: > 0 }
            && request.TraceIds.Distinct().Except(tracesToJudge.Select(trace => trace.TraceId)).Any()
        )
        {
            return ErrorCode.EntityNotFound;
        }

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
        if (templateResult.Value.JudgeTemplates.Length == 0)
        {
            return ErrorCode.InvalidRequest;
        }

        // 4. Judge each trace
        var resultsformatted = new List<(JudgeTemplateViewModel Template, List<TraceJudgeResultViewModel> Results)>();
        foreach (var judge in templateResult.Value.JudgeTemplates)
        {
            var results = new List<TraceJudgeResultViewModel>();
            foreach (var trace in tracesToJudge)
            {
                var result = await JudgeItemAsync(
                    request.UserId,
                    judge.Content,
                    trace.Transcript,
                    safetyReviewEnabledResult.Value,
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
                    safetyReviewEnabledResult.Value,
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

            resultsformatted.Add((judge, results));
        }

        // 5. Persist the run
        JudgeCollection? evaluationCollection = null;
        if (request.IsEvaluation)
        {
            evaluationCollection = new JudgeCollection
            {
                JudgeCollectionId = Guid.NewGuid(),
                ProjectVersionId = request.ProjectVersionId,
                CreatedAt = DateTimeOffset.UtcNow,
                Name = $"Judge Collection {DateTimeOffset.UtcNow}",
                IsEvaluation = true,
            };
            try
            {
                _dbContext.JudgeCollections.Add(evaluationCollection);
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error saving judge collection");
                return ErrorCode.DatabaseError;
            }
        }

        Guid? firstCollectionId = null;
        foreach (var (template, judgeResults) in resultsformatted)
        {
            var judgeCollection = evaluationCollection;
            if (!request.IsEvaluation)
            {
                judgeCollection = await _dbContext.JudgeCollections.FirstOrDefaultAsync(
                    collection =>
                        collection.ProjectVersionId == request.ProjectVersionId
                        && !collection.IsEvaluation
                        && collection.JudgeTemplateId == template.JudgeTemplateId,
                    cancellationToken
                );
                if (judgeCollection is null)
                {
                    judgeCollection = new JudgeCollection
                    {
                        JudgeCollectionId = Guid.NewGuid(),
                        ProjectVersionId = request.ProjectVersionId,
                        JudgeTemplateId = template.JudgeTemplateId,
                        CreatedAt = DateTimeOffset.UtcNow,
                        Name = template.Name,
                        IsEvaluation = false,
                    };
                    try
                    {
                        _dbContext.JudgeCollections.Add(judgeCollection);
                        await _dbContext.SaveChangesAsync(cancellationToken);
                    }
                    catch (DbUpdateException ex)
                    {
                        _dbContext.Entry(judgeCollection).State = EntityState.Detached;
                        Logger.Information(
                            ex,
                            "A concurrent judge run created collection for template {JudgeTemplateId}; reloading it",
                            template.JudgeTemplateId
                        );
                        judgeCollection = await _dbContext.JudgeCollections.FirstOrDefaultAsync(
                            collection =>
                                collection.ProjectVersionId == request.ProjectVersionId
                                && !collection.IsEvaluation
                                && collection.JudgeTemplateId == template.JudgeTemplateId,
                            cancellationToken
                        );
                        if (judgeCollection is null)
                        {
                            Logger.Error(ex, "Error saving judge collection for template {JudgeTemplateId}", template.JudgeTemplateId);
                            return ErrorCode.DatabaseError;
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(ex, "Error saving judge collection for template {JudgeTemplateId}", template.JudgeTemplateId);
                        return ErrorCode.DatabaseError;
                    }
                }
            }

            if (judgeCollection is null)
            {
                Logger.Error("Could not resolve a judge collection for template {JudgeTemplateId}", template.JudgeTemplateId);
                return ErrorCode.DatabaseError;
            }

            var judgeRun = new JudgeRun
            {
                JudgeRunId = Guid.NewGuid(),
                JudgeCollectionId = judgeCollection.JudgeCollectionId,
                ResultsJson = JsonSerializer.Serialize(judgeResults),
                CreatedAt = DateTimeOffset.UtcNow,
                TotalCount = judgeResults.Count,
                TrueCount = judgeResults.Count(r => r.Status == "Success" && r.Verdict == "True"),
                FalseCount = judgeResults.Count(r => r.Status == "Success" && r.Verdict == "False"),
                FailedCount = judgeResults.Count(r => r.Status == "Error"),
                TemplateVersionNumber = template.VersionNumber,
            };

            judgeCollection.judgeRuns.Add(judgeRun);
            firstCollectionId ??= judgeCollection.JudgeCollectionId;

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

        if (!firstCollectionId.HasValue)
        {
            Logger.Error("No judge runs were persisted for project version {ProjectVersionId}", request.ProjectVersionId);
            return ErrorCode.DatabaseError;
        }

        return new JudgeTracesForAxialCodeResponse
        {
            JudgeCollectionId = firstCollectionId.Value,
            Results = resultsformatted.Select(item => item.Results),
        };
    }

    /// <summary>One judge run: its parsed verdict and reasoning.</summary>
    private sealed record JudgeVerdict
    {
        public required bool Result { get; init; }
        public required string Reasoning { get; init; }
    }

    /// <summary>Tokens one or more LLM calls used; zero when the provider reported no usage.</summary>
    private readonly record struct TokenUsage(long Input, long Output)
    {
        public static TokenUsage operator +(TokenUsage a, TokenUsage b) => new(a.Input + b.Input, a.Output + b.Output);
    }

    /// <summary>One run of an item: its outcome, the tokens it used and how many attempts rate limits cost.</summary>
    private sealed record JudgeAttempt(Result<JudgeVerdict> Outcome, TokenUsage Usage, int Attempts);

    // The judge reasons first and then gives its answer; the JSON schema keeps this property order.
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

    /// <summary>
    /// Judges one trace or raw output <see cref="JudgeMetricsSettings.Runs"/> times with the same prompt: the
    /// majority is the verdict and the runs give the consistency. A random subset of the runs then gives the
    /// confidence (see <see cref="VerdictConfidence"/>). When <paramref name="safetyReviewEnabled"/> is set, the stored
    /// reasoning gets one safety review. TraceId, JudgeTemplateId and JudgingTrace are set by the caller.
    /// </summary>
    private async Task<TraceJudgeResultViewModel> JudgeItemAsync(
        Guid userId,
        string judgeInstructions,
        string content,
        bool safetyReviewEnabled,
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

        // At most MaxConcurrency runs are in flight; for Ollama the server-wide request limit applies on top.
        var stopwatch = Stopwatch.StartNew();
        var runs = new JudgeAttempt[_settings.Runs];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, _settings.Runs),
            new ParallelOptions { MaxDegreeOfParallelism = _settings.MaxConcurrency, CancellationToken = cancellationToken },
            async (index, token) => runs[index] = await JudgeWithRateLimitRetryAsync(chatClient, prompt, token)
        );
        stopwatch.Stop();

        var metrics = JudgeConsistency.AggregateRuns(
            runs.Select(r => new JudgeRunOutcome(r.Outcome.IsError ? null : r.Outcome.Value.Result)).ToList()
        );
        var usage = runs.Aggregate(default(TokenUsage), (sum, run) => sum + run.Usage);
        Logger.Information(
            "Judged an item {Runs} times in {Seconds:F1} s: {FailedRuns} failed runs, {RateLimitRetries} rate-limit retries, {InputTokens} input and {OutputTokens} output tokens",
            _settings.Runs,
            stopwatch.Elapsed.TotalSeconds,
            runs.Count(r => r.Outcome.IsError),
            runs.Sum(r => r.Attempts - 1),
            usage.Input,
            usage.Output
        );

        var runViewModels = runs.Select(ToRunViewModel).ToList();
        if (metrics.Answer is null)
        {
            return FailedResult(runs[0].Outcome.ErrorCode!.Value) with
            {
                NRuns = metrics.Runs,
                Runs = runViewModels,
            };
        }

        var successfulRuns = runs.Where(r => !r.Outcome.IsError).Select(r => r.Outcome.Value).ToList();
        var confidence = await MeasureConfidenceAsync(chatClient, prompt, successfulRuns, metrics.Answer.Value, cancellationToken);

        // The stored reasoning is the first run that gave the majority answer. The safety review checks that stored
        // output once per item, not every run.
        var representative = successfulRuns.First(r => r.Result == metrics.Answer);
        var safetyReview = safetyReviewEnabled
            ? await LlmOutputSafetyReviewer.ReviewAsync(chatClient, representative.Reasoning, cancellationToken)
            : null;
        return new TraceJudgeResultViewModel
        {
            TraceId = Guid.Empty,
            JudgeTemplateId = Guid.Empty,
            Status = "Success",
            Verdict = metrics.Answer.Value ? "True" : "False",
            Reasoning = representative.Reasoning,
            Consistency = metrics.Consistency,
            Confidence = confidence?.Confidence,
            ConfidenceRuns = confidence?.ConfidenceRuns,
            LeakageRate = confidence?.LeakageRate,
            ConfidenceStd = confidence?.ConfidenceStd,
            NRuns = metrics.Runs,
            IsTie = metrics.IsTie,
            Runs = runViewModels,
            SafetyReview = safetyReview,
        };
    }

    /// <summary>
    /// Measures the confidence on a random subset of the judge runs that gave the majority verdict (minority runs get
    /// no prefill): each run's reasoning, without its conclusion, is continued with "Verdict:" and the next token's
    /// P(true) is read. Only Ollama can continue an unfinished assistant answer; with other providers the confidence
    /// is not measured (null).
    /// </summary>
    private async Task<ConfidenceMetrics?> MeasureConfidenceAsync(
        IChatClient chatClient,
        string prompt,
        IReadOnlyList<JudgeVerdict> judgeRuns,
        bool majorityVerdict,
        CancellationToken cancellationToken
    )
    {
        var ollama = chatClient.GetService<OllamaGuardedChatClient>();
        if (ollama is null || _settings.ConfidenceRuns == 0)
        {
            Logger.Information("Confidence not measured: the LLM provider cannot continue an unfinished answer");
            return null;
        }

        var majorityRuns = judgeRuns.Where(r => r.Result == majorityVerdict).ToList();
        var selected = VerdictConfidence.SelectConfidenceRuns(majorityRuns, _settings.ConfidenceRuns, Random.Shared);
        var pTrues = new double?[selected.Count];
        var usage = new TokenUsage[selected.Count];
        var stopwatch = Stopwatch.StartNew();
        await Parallel.ForEachAsync(
            Enumerable.Range(0, selected.Count),
            new ParallelOptions { MaxDegreeOfParallelism = _settings.MaxConcurrency, CancellationToken = cancellationToken },
            async (index, token) =>
            {
                var run = selected[index];
                var stripped = VerdictConfidence.StripConclusion(run.Reasoning, _settings.ConclusionMarkers);
                var (userPrompt, assistantPrefix) = VerdictConfidence.BuildPrefillPrompt(prompt, stripped);
                double? pTrue = null;
                try
                {
                    var continuation = await ollama.ContinueAssistantAsync(
                        userPrompt,
                        assistantPrefix,
                        _settings.TopLogprobs,
                        token
                    );
                    usage[index] = new TokenUsage(continuation.InputTokens, continuation.OutputTokens);
                    pTrue = VerdictConfidence.PTrueFromTopLogprobs(continuation.Candidates);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Logger.Warning(ex, "Confidence prefill call failed; the run is left out of the confidence");
                }

                pTrues[index] = pTrue;
                Logger.Information(
                    "Confidence prefill: run verdict {RunVerdict}, p_true {PTrue}, p_verdict {PVerdict}, prefill_failed {PrefillFailed}, reasoning ends \"{ReasoningEnd}\"",
                    run.Result,
                    pTrue,
                    pTrue is null ? null : VerdictConfidence.PVerdict(majorityVerdict, pTrue.Value),
                    pTrue is null,
                    stripped.Length > 200 ? stripped[^200..] : stripped
                );
            }
        );
        stopwatch.Stop();

        var metrics = VerdictConfidence.AggregateConfidence(majorityVerdict, pTrues);
        var total = usage.Aggregate(default(TokenUsage), (sum, u) => sum + u);
        Logger.Information(
            "Measured confidence on {PrefillRuns} of {MajorityRuns} majority runs in {Seconds:F1} s ({ValidRuns} valid, leakage {LeakageRate:P0}): {InputTokens} input and {OutputTokens} output tokens",
            selected.Count,
            majorityRuns.Count,
            stopwatch.Elapsed.TotalSeconds,
            metrics.ConfidenceRuns,
            metrics.LeakageRate,
            total.Input,
            total.Output
        );
        return metrics;
    }

    private static TraceJudgeResultViewModel FailedResult(ErrorCode error) =>
        new()
        {
            TraceId = Guid.Empty,
            JudgeTemplateId = Guid.Empty,
            Status = "Error",
            Error = error.ToString(),
        };

    private static JudgeRunViewModel ToRunViewModel(JudgeAttempt run) =>
        run.Outcome.IsError
            ? new JudgeRunViewModel { Status = "Error", Error = run.Outcome.ErrorCode!.Value.ToString() }
            : new JudgeRunViewModel { Status = "Success", Verdict = run.Outcome.Value.Result ? "True" : "False" };

    /// <summary>Runs the judge once, retrying with exponential backoff while the provider answers 429.</summary>
    private async Task<JudgeAttempt> JudgeWithRateLimitRetryAsync(
        IChatClient chatClient,
        string prompt,
        CancellationToken cancellationToken
    )
    {
        var usage = default(TokenUsage);
        for (var attempt = 1; ; attempt++)
        {
            var (outcome, callUsage) = await JudgeOnceAsync(chatClient, prompt, cancellationToken);
            usage += callUsage;
            if (outcome.ErrorCode != ErrorCode.LlmRateLimited || attempt > _settings.MaxRateLimitRetries)
            {
                return new JudgeAttempt(outcome, usage, attempt);
            }

            var delay = RateLimitBackoff(attempt);
            Logger.Warning(
                "Judge LLM is rate limited; retrying in {DelayMs} ms (attempt {Attempt} of {MaxAttempts})",
                delay.TotalMilliseconds,
                attempt + 1,
                _settings.MaxRateLimitRetries + 1
            );
            await Task.Delay(delay, cancellationToken);
        }
    }

    // 1 s, 2 s, 4 s, ... capped at 30 s, plus up to 250 ms of jitter so parallel runs do not retry in lockstep.
    private static TimeSpan RateLimitBackoff(int attempt) =>
        TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, attempt - 1)))
        + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 250));

    private async Task<(Result<JudgeVerdict> Outcome, TokenUsage Usage)> JudgeOnceAsync(
        IChatClient chatClient,
        string prompt,
        CancellationToken cancellationToken
    )
    {
        string responseText;
        TokenUsage usage;
        try
        {
            var response = await chatClient.GetResponseAsync(
                [new ChatMessage(ChatRole.User, prompt)],
                CreateChatOptions(),
                cancellationToken
            );
            responseText = response.Text;
            usage = new TokenUsage(response.Usage?.InputTokenCount ?? 0, response.Usage?.OutputTokenCount ?? 0);
        }
        catch (Exception ex) when (IsRateLimited(ex))
        {
            return (ErrorCode.LlmRateLimited, default);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.Error(ex, "Error calling judge LLM");
            return (LlmErrors.ToErrorCode(ex), default);
        }

        try
        {
            return (ParseJudgeResponse(responseText), usage);
        }
        catch (JsonException ex)
        {
            Logger.Error(ex, "Failed to parse judge LLM response: {Response}", responseText);
            return (ErrorCode.LlmError, usage);
        }
    }

    private ChatOptions CreateChatOptions() =>
        new() { ResponseFormat = JudgeResponseFormat, Temperature = _settings.Temperature };

    /// <summary>The provider answered 429 Too Many Requests (the guarded Ollama client wraps it in an LlmException).</summary>
    private static bool IsRateLimited(Exception ex) =>
        (ex is LlmException { InnerException: { } inner } ? inner : ex) switch
        {
            ClientResultException { Status: 429 } => true,
            HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => true,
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