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

    private static (IChatClientBuilder Builder, IChatClient Client) CreateChatClient(params string[] responses)
    {
        return CreateChatClientWithResponses(
            responses.SelectMany(response => new[] { response, NoSafetyConcernsResponse }).ToArray()
        );
    }

    private static (IChatClientBuilder Builder, IChatClient Client) CreateChatClientWithResponses(params string[] responses)
    {
        var client = Substitute.For<IChatClient>();
        var queue = new Queue<string>(responses);
        client
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => new ChatResponse(new ChatMessage(
                ChatRole.Assistant,
                queue.Count == 0 ? NoSafetyConcernsResponse : queue.Dequeue()
            )));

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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder);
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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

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
        var (builder, _) = CreateChatClientWithResponses(
            TrueResponse,
            """{"flagged":true,"concerns":["The reasoning uses a demeaning stereotype."]}"""
        );
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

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
        var (builder, _) = CreateChatClientWithResponses(TrueResponse, "not JSON");
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("True");
        item.SafetyReview!.Status.ShouldBe("unavailable");
        item.SafetyReview.Message.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task WhenSafetyReviewIsDisabled_DoesNotMakeTheAdditionalLlmRequest()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(
            context,
            CreateMediator(safetyReviewEnabled: false),
            builder
        );

        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value!.Results.Single().First().SafetyReview.ShouldBeNull();
        await client.Received(1).GetResponseAsync(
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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder);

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
        var mediator = CreateMediator(transcripts: Transcripts(_traceId1, _traceId2));
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder);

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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        _ = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        await client
            .Received(1)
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
    public async Task WhenLlmReturnsUnusableResponse_CallLlmOnlyOncePerTrace()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient("not json at all");
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        _ = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        await client
            .Received(1)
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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.DatabaseError);
    }
}