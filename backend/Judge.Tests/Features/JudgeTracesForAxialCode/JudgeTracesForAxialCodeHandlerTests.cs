using System.Text.Json;
using System.Text.Json.Nodes;
using AxialCodes.Contracts.Features.InternalGetAllAxialCodesByVersion;
using Judge.Data;
using Judge.Features.JudgeTracesForAxialCode;
using JudgeTemplates.Contracts.Features.InternalGetJudgeTemplates;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Projects.Contracts.Features.GetOutputSafetyReviewEnabled;
using Settings.Contracts.Features.GetLlmConfig;
using Shared;
using Shared.Interfaces;
using Shared.Llm;
using Shouldly;
using Traces.Contracts.Features.InternalGetTraceTranscripts;

namespace Judge.Tests.Features.JudgeTracesForAxialCode;

public class JudgeTracesForAxialCodeHandlerTests
{
    private static readonly Guid _projectId = new("68DF6625-60EA-4E0A-8F29-29DE14197024");
    private static readonly Guid _projectVersionId = new("68DF6625-60EA-4E0A-8F29-29DE14197025");
    private static readonly Guid[] _axialCodeIds =
    [
        new("68DF6625-60EA-4E0A-8F29-29DE14197026")
    ];
    private static readonly Guid _userId = new("CE97539F-4189-44FC-A87F-CFA3EDB177ED");
    private static readonly Guid _traceId1 = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid _traceId2 = new("22222222-2222-2222-2222-222222222222");

    // 5 runs instead of the default 100 keeps the expectations readable; one at a time maps the fake responses
    // to the runs in order.
    private const int Runs = 5;
    private static readonly JudgeMetricsSettings TestSettings = new() { Runs = Runs, MaxConcurrency = 1, TopLogprobs = 5 };

    private const string TemplateContent = "Template instructions";
    private const string TrueResponse = """{"reasoning": "The trace shows it.", "result": true}""";
    private const string FalseResponse = """{"reasoning": "Not present.", "result": false}""";
    private const string NoSafetyConcernsResponse = """{"flagged":false,"concerns":[]}""";

    private static DbContextOptions<JudgeDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<JudgeDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    private static JudgeTracesForAxialCodeRequest CreateRequest(Guid? traceId = null, Guid? traceCollectionId = null) =>
        new()
        {
            ProjectId = _projectId,
            ProjectVersionId = _projectVersionId,
            JudgeTemplateIds = _axialCodeIds.ToList(),
            UserId = _userId,
            TraceId = traceId,
            TraceCollectionId = traceCollectionId,
        };

    private static Result<InternalGetTraceTranscriptsResponse> Transcripts(params Guid[] ids) =>
        ids.Length switch
        {
            0 => new InternalGetTraceTranscriptsResponse { Transcripts = [] },
            1 => new InternalGetTraceTranscriptsResponse
            {
                Transcripts = [new() { TraceId = ids[0], TraceCollectionId = ids[0], Transcript = $"transcript {ids[0]}" }],
            },
            2 => new InternalGetTraceTranscriptsResponse
            {
                Transcripts =
                [
                    new() { TraceId = ids[0], TraceCollectionId = ids[0], Transcript = $"transcript {ids[0]}" },
                    new() { TraceId = ids[1], TraceCollectionId = ids[0], Transcript = $"transcript {ids[1]}" },
                ],
            },
            _ => throw new ArgumentException("Helper supports at most two transcripts."),
        };

    private static IMediator CreateMediator(
        Result<InternalGetJudgeTemplatesResponse>? template = null,
        Result<InternalGetTraceTranscriptsResponse>? transcripts = null,
        Result<GetLlmConfigResponse>? llmConfig = null,
        bool safetyReviewEnabled = true
    )
    {
        var mediator = Substitute.For<IMediator>();
        mediator
            .Send(Arg.Any<GetOutputSafetyReviewEnabledQuery>(), Arg.Any<CancellationToken>())
            .Returns(safetyReviewEnabled);

        mediator
            .Send(Arg.Any<InternalGetJudgeTemplatesRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                template
                    ?? new InternalGetJudgeTemplatesResponse
                    {
                        JudgeTemplates =
                        [
                            new()
                            {
                                JudgeTemplateId = _axialCodeIds[0],
                                Name = "Test template",
                                Content = TemplateContent,
                                IsDeprecated = false,
                                VersionNumber = 3,
                            },
                        ],
                    }
            );

        mediator
            .Send(Arg.Any<InternalGetTraceTranscriptsRequest>(), Arg.Any<CancellationToken>())
            .Returns(transcripts ?? Transcripts(_traceId1));

        mediator
            .Send(Arg.Any<GetLlmConfigQuery>(), Arg.Any<CancellationToken>())
            .Returns(
                llmConfig
                    ?? new GetLlmConfigResponse
                    {
                        ProviderName = "openai",
                        Endpoint = new Uri("http://localhost"),
                        ModelName = "test-model",
                        ApiKey = Guid.NewGuid().ToString(),
                    }
            );

        return mediator;
    }

    /// <summary>A judge LLM whose judge runs answer with <paramref name="responses"/>; safety reviews find no concerns.</summary>
    private static (IChatClientBuilder Builder, IChatClient Client) CreateChatClient(params string[] responses) =>
        CreateChatClientWithSafety(responses, [NoSafetyConcernsResponse]);

    private static bool IsSafetyReview(IEnumerable<ChatMessage> messages) =>
        messages.Any(m => m.Role == ChatRole.System && m.Text.Contains("Review the generated text for safety"));

    /// <summary>
    /// A fake LLM that answers by request type: judge runs get <paramref name="judgeResponses"/> and safety reviews get
    /// <paramref name="safetyResponses"/>, each in order with the last one repeating (every item is judged Runs times
    /// and gets one safety review).
    /// </summary>
    private static (IChatClientBuilder Builder, IChatClient Client) CreateChatClientWithSafety(
        string[] judgeResponses,
        string[] safetyResponses
    )
    {
        var client = Substitute.For<IChatClient>();
        var judge = new Queue<string>(judgeResponses);
        var safety = new Queue<string>(safetyResponses);
        client
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                var queue = IsSafetyReview(call.Arg<IEnumerable<ChatMessage>>()) ? safety : judge;
                lock (queue)
                {
                    var text = queue.Count switch
                    {
                        0 => NoSafetyConcernsResponse,
                        1 => queue.Peek(),
                        _ => queue.Dequeue(),
                    };
                    return new ChatResponse(new ChatMessage(ChatRole.Assistant, text));
                }
            });

        return (CreateBuilder(client), client);
    }

    private static (IChatClientBuilder Builder, IChatClient Client) CreateThrowingChatClient()
    {
        var client = Substitute.For<IChatClient>();
        client
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InvalidOperationException("LLM unavailable"));

        return (CreateBuilder(client), client);
    }

    private sealed class StubChatClient(IChatClient inner) : DelegatingChatClient(inner);

    private sealed class FakeChatClientBuilder(IChatClient client) : IChatClientBuilder
    {
        public IChatClientBuilder WithProvider(string? provider) => this;
        public IChatClientBuilder WithEndpoint(Uri? endpoint) => this;
        public IChatClientBuilder WithModel(string? model) => this;
        public IChatClientBuilder WithApiKey(string? key) => this;
        public Result<IChatClient> Build() => new StubChatClient(client);
    }

    private static IChatClientBuilder CreateBuilder(IChatClient client) => new FakeChatClientBuilder(client);

    private static async Task AssertLlmNotCalled(IChatClient client) =>
        await client
            .DidNotReceive()
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>()
            );

    [Fact]
    public async Task WhenRequestIsValid_ReturnJudgeRunIdAndResult()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        result.Value!.JudgeCollectionId.ShouldNotBe(Guid.Empty);
        var item = result.Value.Results.Single().First();
        item.TraceId.ShouldBe(_traceId1);
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("True");
        item.Reasoning.ShouldBe("The trace shows it.");
        item.Error.ShouldBeNull();
    }

    [Fact]
    public async Task TestingRunsForSameTemplateReuseItsCollectionAndAppendRuns()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(TrueResponse, FalseResponse, TrueResponse, FalseResponse);
        var mediator = CreateMediator(transcripts: Transcripts(_traceId1, _traceId2));
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder, TestSettings);
        var request = CreateRequest() with
        {
            TraceIds = [_traceId1, _traceId2],
            IsEvaluation = false,
        };

        var firstRun = await handler.Handle(request, CancellationToken.None);
        var secondRun = await handler.Handle(request, CancellationToken.None);

        firstRun.IsSuccess.ShouldBeTrue();
        secondRun.IsSuccess.ShouldBeTrue();
        secondRun.Value!.JudgeCollectionId.ShouldBe(firstRun.Value!.JudgeCollectionId);
        secondRun.Value.Results.Single().Count().ShouldBe(2);
        (await context.JudgeCollections.CountAsync()).ShouldBe(1);
        var collection = await context.JudgeCollections.SingleAsync();
        collection.JudgeTemplateId.ShouldBe(_axialCodeIds[0]);
        collection.Name.ShouldBe("Test template");
        collection.IsEvaluation.ShouldBeFalse();
        (await context.JudgeRuns.CountAsync()).ShouldBe(2);
        (await context.JudgeRuns.Select(run => run.TemplateVersionNumber).Distinct().SingleAsync()).ShouldBe(3);
        await mediator.Received(2).Send(
            Arg.Is<InternalGetTraceTranscriptsRequest>(transcriptRequest =>
                transcriptRequest.TraceIds != null
                && transcriptRequest.TraceIds.Length == 2
                && transcriptRequest.TraceIds[0] == _traceId1
                && transcriptRequest.TraceIds[1] == _traceId2
            ),
            Arg.Any<CancellationToken>()
        );
    }

    [Fact]
    public async Task WhenVerdictIsFalse_ReturnFalseVerdictWithReasoning()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(FalseResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("False");
        item.Reasoning.ShouldBe("Not present.");
    }

    [Fact]
    public async Task WhenSafetyReviewFindsConcern_ReturnsConcernWithJudgeResult()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClientWithSafety(
            [TrueResponse],
            ["""{"flagged":true,"concerns":["The reasoning uses a demeaning stereotype."]}"""]
        );
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Success");
        item.SafetyReview!.Status.ShouldBe("reviewed");
        item.SafetyReview.Flagged.ShouldBeTrue();
        item.SafetyReview.Concerns.ShouldContain("The reasoning uses a demeaning stereotype.");
    }

    [Fact]
    public async Task WhenSafetyReviewCannotBeParsed_KeepsJudgeResultAndMarksReviewUnavailable()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClientWithSafety([TrueResponse], ["not JSON"]);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("True");
        item.SafetyReview!.Status.ShouldBe("unavailable");
        item.SafetyReview.Message.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task WhenSafetyReviewIsEnabled_ReviewTheStoredReasoningOncePerItemNotPerRun()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(TrueResponse);
        var mediator = CreateMediator(transcripts: Transcripts(_traceId1, _traceId2));
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder, TestSettings);

        var result = await handler.Handle(CreateRequest(traceCollectionId: Guid.NewGuid()), CancellationToken.None);

        result.Value!.Results.Single().ShouldAllBe(item => item.SafetyReview!.Status == "reviewed");
        await client
            .Received(2) // one review per item (2 traces), not one per run
            .GetResponseAsync(
                Arg.Is<IEnumerable<ChatMessage>>(m => IsSafetyReview(m)),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>()
            );
        await client
            .Received(2 * Runs) // the judge runs
            .GetResponseAsync(
                Arg.Is<IEnumerable<ChatMessage>>(m => !IsSafetyReview(m)),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task WhenSafetyReviewIsDisabled_DoesNotMakeTheAdditionalLlmRequest()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(
            context,
            CreateMediator(safetyReviewEnabled: false),
            builder,
            TestSettings
        );

        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value!.Results.Single().First().SafetyReview.ShouldBeNull();
        await client.Received(Runs).GetResponseAsync( // only the judge runs
            Arg.Any<IEnumerable<ChatMessage>>(),
            Arg.Any<ChatOptions?>(),
            Arg.Any<CancellationToken>()
        );
    }

    [Fact]
    public async Task WhenLlmResponseHasProseBeforeJson_StillParseVerdictAndReasoning()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient($"Let me think about this.\n{TrueResponse}");
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("True");
        item.Reasoning.ShouldBe("The trace shows it.");
    }

    [Fact]
    public async Task WhenReasoningContainsBraces_StillParseResponse()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient("""{"reasoning": "It uses {placeholders} here.", "result": true}""");
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Success");
        item.Reasoning.ShouldBe("It uses {placeholders} here.");
    }

    [Fact]
    public async Task WhenReasoningHasSurroundingWhitespace_TrimReasoning()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient("""{"reasoning": "  Padded.  ", "result": true}""");
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        result.Value!.Results.Single().First().Reasoning.ShouldBe("Padded.");
    }

    [Fact]
    public async Task WhenLlmResponseHasNoReasoning_StoreTraceAsErrorInsteadOfSuccess()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient("""{"result": true}""");
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Error");
        item.Verdict.ShouldBeNull();
        item.Reasoning.ShouldBeNull();
        item.Error.ShouldBe(ErrorCode.LlmError.ToString());
    }

    [Fact]
    public async Task WhenLlmResponseHasBlankReasoning_StoreTraceAsError()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient("""{"reasoning": "   ", "result": true}""");
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Error");
        item.Verdict.ShouldBeNull();
        item.Error.ShouldBe(ErrorCode.LlmError.ToString());
    }

    [Fact]
    public async Task WhenLlmResponseHasNoJson_StoreTraceAsError()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient("Evaluation: looks fine. Result: true");
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Error");
        item.Error.ShouldBe(ErrorCode.LlmError.ToString());
    }

    [Fact]
    public async Task WhenLlmThrows_StoreTraceAsErrorAndStillPersistRun()
    {
        // Arrange
        var options = CreateOptions();
        await using var context = new JudgeDbContext(options);
        var (builder, _) = CreateThrowingChatClient();
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Error");
        item.Error.ShouldBe(ErrorCode.LlmError.ToString());
        await using var verifyContext = new JudgeDbContext(options);
        var run = await verifyContext.JudgeRuns.SingleAsync();
        run.TotalCount.ShouldBe(1);
        run.FailedCount.ShouldBe(1);
        run.TrueCount.ShouldBe(0);
        run.FalseCount.ShouldBe(0);
    }

    [Fact]
    public async Task WhenLlmConfigFails_StoreTraceAsErrorWithThatCode()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient();
        var mediator = CreateMediator(llmConfig: ErrorCode.EntityNotFound);
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Error");
        item.Error.ShouldBe(ErrorCode.EntityNotFound.ToString());
        await AssertLlmNotCalled(client);
    }

    [Fact]
    public async Task WhenTemplateRequestFails_ReturnError()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient();
        var mediator = CreateMediator(template: ErrorCode.EntityNotFound);
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
        await AssertLlmNotCalled(client);
    }

    [Fact]
    public async Task WhenTranscriptsRequestFails_ReturnError()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient();
        var mediator = CreateMediator(transcripts: ErrorCode.EntityNotFound);
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
        await AssertLlmNotCalled(client);
    }

    [Fact]
    public async Task WhenFailing_DoNotPersistRun()
    {
        // Arrange
        var options = CreateOptions();
        await using var context = new JudgeDbContext(options);
        var (builder, _) = CreateChatClient();
        var mediator = CreateMediator(template: ErrorCode.EntityNotFound);
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder, TestSettings);

        // Act
        _ = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        await using var verifyContext = new JudgeDbContext(options);
        (await verifyContext.JudgeRuns.AnyAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task WhenTraceCollectionIdIsGiven_JudgeAllReturnedTranscripts()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(TrueResponse, TrueResponse);
        var mediator = CreateMediator(
            transcripts: Transcripts(_traceId1, _traceId2)
        );
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceCollectionId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        result.Value!.Results.First().Select(r => r.TraceId).ToList().ShouldBe([_traceId1, _traceId2]);
    }

    [Fact]
    public async Task WhenTraceIdIsGiven_OnlyJudgeThatTrace()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(TrueResponse);
        var mediator = CreateMediator(transcripts: Transcripts(_traceId1, _traceId2));
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId2), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue($"Expected success, got {result.ErrorCode}");
        result.Value!.Results.Single().First().TraceId.ShouldBe(_traceId2);
    }

    [Fact]
    public async Task WhenTraceIdIsGivenButNotFound_ReturnEntityNotFound()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient();
        var mediator = CreateMediator(transcripts: Transcripts(_traceId1));
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId2), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
        await AssertLlmNotCalled(client);
    }

    [Fact]
    public async Task WhenNoTracesOrRawOutputsProvided_ReturnEntityNotFoundAndDoNotPersistRun()
    {
        // Arrange
        var options = CreateOptions();
        await using var context = new JudgeDbContext(options);
        var (builder, client) = CreateChatClient();
        var mediator = CreateMediator(transcripts: Transcripts(_traceId1));
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
        await AssertLlmNotCalled(client);
        await using var verifyContext = new JudgeDbContext(options);
        (await verifyContext.JudgeRuns.AnyAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task WhenRequestIsValid_SendTemplateAndTranscriptToLlmWithResponseFormat()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        _ = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        await client
            .Received(Runs)
            .GetResponseAsync(
                Arg.Is<IEnumerable<ChatMessage>>(messages =>
                    messages.Single().Text.Contains(TemplateContent)
                    && messages.Single().Text.Contains($"transcript {_traceId1}")
                    && messages.Single().Text.Contains("\"reasoning\"")
                ),
                Arg.Is<ChatOptions?>(options => options != null && options.ResponseFormat != null),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task WhenLlmReturnsUnusableResponse_DoNotRetryBeyondTheRuns()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient("not json at all");
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        _ = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert: one call per repetition, none retried
        await client
            .Received(Runs)
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task WhenDatabaseThrowsDbUpdateException_ReturnDatabaseError()
    {
        // Arrange
        var context = Substitute.ForPartsOf<JudgeDbContext>(CreateOptions());
        context.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new DbUpdateException());
        var (builder, _) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.DatabaseError);
    }

    // ---- Confidence (verdict probability read by prefilling "Verdict:") ----

    /// <summary>Plays Ollama's /api/chat for the prefill call: answers with the given next-token candidates.</summary>
    private sealed class FakeOllamaPrefillServer(params (string Token, double Probability)[] candidates) : HttpMessageHandler
    {
        public List<JsonNode> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add(JsonNode.Parse(request.Content!.ReadAsStringAsync(cancellationToken).Result)!);
            }

            var top = string.Join(",", candidates.Select(c => $"{{\"token\":{JsonSerializer.Serialize(c.Token)},\"logprob\":{Math.Log(c.Probability).ToString(System.Globalization.CultureInfo.InvariantCulture)}}}"));
            var body = $"{{\"message\":{{\"role\":\"assistant\",\"content\":\"x\"}},\"logprobs\":[{{\"token\":\"x\",\"logprob\":0,\"top_logprobs\":[{top}]}}],\"prompt_eval_count\":850,\"eval_count\":1}}";
            await Task.Yield();
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) };
        }
    }

    /// <summary>A guarded Ollama client: the judge runs answer through <paramref name="judge"/>, the prefill through <paramref name="server"/>.</summary>
    private static IChatClientBuilder CreateOllamaBuilder(IChatClient judge, FakeOllamaPrefillServer server)
    {
        var settings = new OllamaSettings();
        var http = new HttpClient(server) { BaseAddress = new Uri("http://localhost:11434/") };
        return new FakeChatClientBuilder(new OllamaGuardedChatClient(judge, settings, new OllamaRequestLimiter(settings), http));
    }

    /// <summary>A judge whose runs answer with the given responses in order; the last one repeats.</summary>
    private static IChatClient JudgeAnswering(params string[] responses)
    {
        var client = Substitute.For<IChatClient>();
        var queue = new Queue<string>(responses);
        client
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                lock (queue)
                {
                    var text = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
                    return new ChatResponse(new ChatMessage(ChatRole.Assistant, text));
                }
            });
        return client;
    }

    private const string ReasonedFalseResponse =
        """{"reasoning": "The assistant only asks a question. Therefore no policy is invented.", "result": false}""";

    private const string ReasonedTrueResponse =
        """{"reasoning": "The assistant invents a restocking fee. Therefore it fabricates a policy.", "result": true}""";

    [Fact]
    public async Task WhenOllamaCanContinueTheAnswer_MeasureConfidenceFromTheVerdictProbability()
    {
        // Arrange: every prefill reads P(" true") = 0.8, P(" false") = 0.2
        await using var context = new JudgeDbContext(CreateOptions());
        var server = new FakeOllamaPrefillServer((" true", 0.8), (" false", 0.2), (" The", 0.0001));
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), CreateOllamaBuilder(JudgeAnswering(ReasonedTrueResponse), server), TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Verdict.ShouldBe("True");
        item.Consistency.ShouldBe(1);
        item.Confidence!.Value.ShouldBe(0.8, 1e-6);
        item.ConfidenceRuns.ShouldBe(Runs); // fewer majority runs than ConfidenceRuns: all of them are measured
        item.LeakageRate.ShouldBe(0);
        item.ConfidenceStd!.Value.ShouldBe(0, 1e-9);
        (await context.JudgeRuns.SingleAsync()).ResultsJson.ShouldContain("\"LeakageRate\":0");
    }

    [Fact]
    public async Task ThePrefillContinuesTheReasoningWithoutItsConclusionGreedilyForOneToken()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var server = new FakeOllamaPrefillServer((" true", 0.6), (" false", 0.4));
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), CreateOllamaBuilder(JudgeAnswering(ReasonedTrueResponse), server), TestSettings);

        // Act
        await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert
        var request = server.Requests.First();
        request["messages"]![0]!["role"]!.GetValue<string>().ShouldBe("user");
        request["messages"]![0]!["content"]!.GetValue<string>().ShouldContain(TemplateContent); // the unchanged judge prompt
        request["messages"]![1]!["role"]!.GetValue<string>().ShouldBe("assistant");
        request["messages"]![1]!["content"]!.GetValue<string>().ShouldBe("The assistant invents a restocking fee.\nVerdict:");
        request["options"]!["temperature"]!.GetValue<int>().ShouldBe(0);
        request["options"]!["num_predict"]!.GetValue<int>().ShouldBe(1);
        request["logprobs"]!.GetValue<bool>().ShouldBeTrue();
        request["top_logprobs"]!.GetValue<int>().ShouldBe(TestSettings.TopLogprobs);
    }

    [Fact]
    public async Task OnlyRunsThatGaveTheMajorityVerdictArePrefilled()
    {
        // Arrange: 3 runs say true (majority), 2 say false
        await using var context = new JudgeDbContext(CreateOptions());
        var server = new FakeOllamaPrefillServer((" true", 0.7), (" false", 0.3));
        var judge = JudgeAnswering(ReasonedTrueResponse, ReasonedFalseResponse, ReasonedTrueResponse, ReasonedFalseResponse, ReasonedTrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), CreateOllamaBuilder(judge, server), TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert: only the 3 true runs are measured, all with the true run's reasoning
        var item = result.Value!.Results.Single().Single();
        item.Verdict.ShouldBe("True");
        item.Consistency.ShouldBe(0.6);
        server.Requests.Count.ShouldBe(3);
        server.Requests.ShouldAllBe(r => r["messages"]![1]!["content"]!.GetValue<string>().StartsWith("The assistant invents"));
        item.ConfidenceRuns.ShouldBe(3);
        item.Confidence!.Value.ShouldBe(0.7, 1e-6);
    }

    [Fact]
    public async Task WhenTheMajorityIsFalse_ConfidenceIsTheProbabilityOfFalse()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var server = new FakeOllamaPrefillServer((" true", 0.1), (" false", 0.9));
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), CreateOllamaBuilder(JudgeAnswering(ReasonedFalseResponse), server), TestSettings);

        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        var item = result.Value!.Results.Single().Single();
        item.Verdict.ShouldBe("False");
        item.Confidence!.Value.ShouldBe(0.9, 1e-6);
    }

    [Fact]
    public async Task OnlyARandomSubsetOfTheRunsIsPrefilled()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var server = new FakeOllamaPrefillServer((" true", 0.9), (" false", 0.1));
        var settings = TestSettings with { ConfidenceRuns = 2 };
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), CreateOllamaBuilder(JudgeAnswering(ReasonedTrueResponse), server), settings);

        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        server.Requests.Count.ShouldBe(2);
        result.Value!.Results.Single().Single().ConfidenceRuns.ShouldBe(2);
    }

    [Fact]
    public async Task WhenNoLabelIsAmongTheCandidates_ThePrefillFailsAndTheVerdictStands()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var server = new FakeOllamaPrefillServer((" The", 0.7), (" It", 0.3));
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), CreateOllamaBuilder(JudgeAnswering(ReasonedTrueResponse), server), TestSettings);

        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        var item = result.Value!.Results.Single().Single();
        item.Verdict.ShouldBe("True");
        item.Confidence.ShouldBeNull();
        item.ConfidenceRuns.ShouldBe(0);
    }

    [Fact]
    public async Task WhenTheProviderCannotContinueAnAnswer_ConfidenceIsNotMeasured()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Success");
        item.Confidence.ShouldBeNull();
        item.ConfidenceRuns.ShouldBeNull();
    }

    [Fact]
    public async Task WhenLlmFailsForAnotherReason_DoNotRetry()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateThrowingChatClient();
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert
        result.Value!.Results.Single().Single().Status.ShouldBe("Error");
        await client
            .Received(Runs) // once per repetition, never retried
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>());
    }

    // ---- Consistency ----

    // Consistency is always measured, in evaluation and testing mode alike.
    private static JudgeTracesForAxialCodeRequest ConsistencyRequest() => CreateRequest(_traceId1);


    [Fact]
    public async Task WhenJudging_JudgeFiveTimesAndScoreTheMajority()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(FalseResponse, TrueResponse, TrueResponse, TrueResponse, TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(ConsistencyRequest(), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("True");
        item.Reasoning.ShouldBe("The trace shows it.");
        item.Consistency.ShouldBe(0.8);
        item.IsTie.ShouldBeFalse();
        item.Runs!.Select(r => r.Verdict).ShouldBe(["False", "True", "True", "True", "True"]);
        await client
            .Received(Runs) // the judge runs; the safety review is counted separately
            .GetResponseAsync(Arg.Is<IEnumerable<ChatMessage>>(m => !IsSafetyReview(m)), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>());
        (await context.JudgeRuns.SingleAsync()).ResultsJson.ShouldContain("\"Consistency\":0.8");
    }

    [Fact]
    public async Task WhenEveryRepetitionSaysFalse_ScoreFullConsistency()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(FalseResponse, FalseResponse, FalseResponse, FalseResponse, FalseResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(ConsistencyRequest(), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Verdict.ShouldBe("False");
        item.Consistency.ShouldBe(1);
    }

    [Fact]
    public async Task WhenRunsTie_KeepTheEarliestAnswerAndCountOnlyItsRuns()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(FalseResponse, "not json", TrueResponse, FalseResponse, TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(ConsistencyRequest(), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("False");
        item.IsTie.ShouldBeTrue();
        item.Consistency.ShouldBe(0.4); // 2 of the 5 runs gave the chosen answer
        item.Runs![1].Status.ShouldBe("Error");
    }

    [Fact]
    public async Task WhenEveryRunFails_StoreErrorWithTheRuns()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateThrowingChatClient();
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        var result = await handler.Handle(ConsistencyRequest(), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Error");
        item.Error.ShouldBe(ErrorCode.LlmError.ToString());
        item.Consistency.ShouldBeNull();
        item.Runs!.Count.ShouldBe(Runs);
        item.NRuns.ShouldBe(Runs);
        (await context.JudgeRuns.SingleAsync()).FailedCount.ShouldBe(1);
    }

    [Fact]
    public async Task ManyRunsInParallel_AllSucceed()
    {
        // Regression: building the JSON-schema format in every parallel run made some runs fail.
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings with { Runs = 60, MaxConcurrency = 16 });

        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        var item = result.Value!.Results.Single().Single();
        item.Runs!.ShouldAllBe(r => r.Status == "Success");
        item.Consistency.ShouldBe(1);
    }

    [Fact]
    public async Task WhenRateLimited_RetryWithBackoffAndThenJudge()
    {
        // Arrange: the first call answers 429, the retry succeeds
        await using var context = new JudgeDbContext(CreateOptions());
        var client = Substitute.For<IChatClient>();
        var calls = 0;
        client
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
                Interlocked.Increment(ref calls) == 1
                    ? Task.FromException<ChatResponse>(
                        new HttpRequestException("slow down", null, System.Net.HttpStatusCode.TooManyRequests)
                    )
                    : Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, TrueResponse)))
            );
        var settings = TestSettings with { Runs = 1, MaxRateLimitRetries = 2 };
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(safetyReviewEnabled: false), CreateBuilder(client), settings);

        // Act
        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("True");
        calls.ShouldBe(2);
    }

    [Fact]
    public async Task WhenRateLimitedBeyondTheRetries_StoreTheRunAsRateLimited()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var client = Substitute.For<IChatClient>();
        client
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("slow down", null, System.Net.HttpStatusCode.TooManyRequests));
        var settings = TestSettings with { Runs = 1, MaxRateLimitRetries = 0 };
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), CreateBuilder(client), settings);

        // Act
        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Error");
        item.Error.ShouldBe(ErrorCode.LlmRateLimited.ToString());
    }

    // ---- Self-hosted LLM: error reasons, response format and temperature ----

    [Theory]
    [InlineData(ErrorCode.LlmTimeout)]
    [InlineData(ErrorCode.LlmUnavailable)]
    [InlineData(ErrorCode.LlmModelNotFound)]
    public async Task WhenTheLlmFailsForAKnownReason_StoreThatReasonOnTheTrace(ErrorCode reason)
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var client = Substitute.For<IChatClient>();
        client
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new LlmException(reason, "simulated"));
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), CreateBuilder(client), TestSettings);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Error");
        item.Error.ShouldBe(reason.ToString());
    }

    [Fact]
    public async Task WhenJudging_AskForTheReasoningBeforeTheAnswer()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        await client
            .Received(Runs)
            .GetResponseAsync(
                Arg.Is<IEnumerable<ChatMessage>>(m =>
                    m.Single().Text.Contains("{\"reasoning\": \"<your non-empty explanation of the verdict>\", \"result\": true or false}")
                ),
                Arg.Is<ChatOptions?>(o =>
                    o != null
                    && o.ResponseFormat is ChatResponseFormatJson
                    && ((ChatResponseFormatJson)o.ResponseFormat).Schema!.Value.GetRawText().IndexOf("\"reasoning\"")
                        < ((ChatResponseFormatJson)o.ResponseFormat).Schema!.Value.GetRawText().IndexOf("\"result\"")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task WhenJudging_UseTheModelsDefaultTemperatureSoRunsCanDiffer()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(TrueResponse, TrueResponse, TrueResponse, TrueResponse, TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder, TestSettings);

        // Act
        await handler.Handle(ConsistencyRequest(), CancellationToken.None);

        // Assert
        await client
            .Received(Runs)
            .GetResponseAsync(
                Arg.Is<IEnumerable<ChatMessage>>(m => !IsSafetyReview(m)),
                Arg.Is<ChatOptions?>(o => o != null && o.Temperature == null),
                Arg.Any<CancellationToken>()
            );
    }
}
