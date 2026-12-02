using AxialCodes.Contracts.Features.InternalGetAllAxialCodesByVersion;
using Judge.Data;
using Judge.Features.JudgeTracesForAxialCode;
using JudgeTemplates.Contracts.Features.InternalGetJudgeTemplates;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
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
    {
        new("68DF6625-60EA-4E0A-8F29-29DE14197026")
    };
    private static readonly Guid _userId = new("CE97539F-4189-44FC-A87F-CFA3EDB177ED");
    private static readonly Guid _traceId1 = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid _traceId2 = new("22222222-2222-2222-2222-222222222222");

    private const string TemplateContent = "Template instructions";
    private const string TrueResponse = """{"reasoning": "The trace shows it.", "result": true}""";
    private const string FalseResponse = """{"reasoning": "Not present.", "result": false}""";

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

    private static Result<InternalGetAllAxialCodesByVersionResponse> AxialCodes(params Guid[] traceIds) =>
        new InternalGetAllAxialCodesByVersionResponse
        {
            AxialCodes =
            [
                new()
                {
                    AxialCodeId = _axialCodeIds[0],
                    Label = "Test Label",
                    Description = "Test Description",
                    IsActive = true,
                    TraceIds = traceIds.ToList(),
                },
            ],
        };

    // Target-typed new() avoids naming the transcript item type.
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
        Result<GetLlmConfigResponse>? llmConfig = null
    )
    {
        var mediator = Substitute.For<IMediator>();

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
                                JudgeTemplateId = Guid.NewGuid(),
                                Content = TemplateContent,
                                IsDeprecated = false,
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
        var client = Substitute.For<IChatClient>();
        var queue = new Queue<string>(responses);
        client
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => new ChatResponse(new ChatMessage(ChatRole.Assistant, queue.Dequeue())));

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
        result.IsSuccess.ShouldBeTrue();
        result.Value!.JudgeCollectionId.ShouldNotBe(Guid.Empty);
        var item = result.Value.Results.Single().First();
        item.TraceId.ShouldBe(_traceId1);
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("True");
        item.Reasoning.ShouldBe("The trace shows it.");
        item.Error.ShouldBeNull();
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
        result.IsSuccess.ShouldBeTrue();
        var item = result.Value!.Results.Single().First();
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("False");
        item.Reasoning.ShouldBe("Not present.");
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
        result.IsSuccess.ShouldBeTrue();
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
        result.IsSuccess.ShouldBeTrue();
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
        var mediator = CreateMediator(
            transcripts: Transcripts(_traceId1, _traceId2)
        );
        var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder);

        // Act
        var result = await handler.Handle(CreateRequest(traceCollectionId: _traceId1), CancellationToken.None);

        // Assert
        result.IsSuccess.ShouldBeTrue();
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
        result.IsSuccess.ShouldBeTrue();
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

    // TODO: replace with correct test
    //[Fact]
    //public async Task WhenNoTracesMatch_ReturnSuccessWithEmptyRun()
    //{
    //    // Arrange
    //    var options = CreateOptions();
    //    await using var context = new JudgeDbContext(options);
    //    var (builder, client) = CreateChatClient();
    //    var mediator = CreateMediator( transcripts: Transcripts(_traceId1));
    //    var handler = new JudgeTracesForAxialCodeHandler(context, mediator, builder);

    //    // Act
    //    var result = await handler.Handle(CreateRequest(), CancellationToken.None);

    //    // Assert
    //    result.IsSuccess.ShouldBeTrue();
    //    result.Value!.Results.ShouldBeEmpty();
    //    await AssertLlmNotCalled(client);
    //    await using var verifyContext = new JudgeDbContext(options);
    //    (await verifyContext.JudgeRuns.SingleAsync()).TotalCount.ShouldBe(0);
    //}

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

    // ---- Verdict confidence ----

    /// <summary>A chat response whose raw OpenAI completion carries log probabilities for the verdict token.</summary>
    private static ChatResponse ResponseWithLogprobs(string text, double trueProbability)
    {
#pragma warning disable OPENAI001 // test-only factory overloads are marked experimental
        var completion = OpenAI.Chat.OpenAIChatModelFactory.ChatCompletion(
            contentTokenLogProbabilities:
            [
                OpenAI.Chat.OpenAIChatModelFactory.ChatTokenLogProbabilityDetails(token: "{\"reasoning\":\"x\",\"result\":", logProbability: 0f),
                OpenAI.Chat.OpenAIChatModelFactory.ChatTokenLogProbabilityDetails(
                    token: "true",
                    logProbability: (float)Math.Log(trueProbability),
                    topLogProbabilities:
                    [
                        OpenAI.Chat.OpenAIChatModelFactory.ChatTokenTopLogProbabilityDetails("true", (float)Math.Log(trueProbability)),
                        OpenAI.Chat.OpenAIChatModelFactory.ChatTokenTopLogProbabilityDetails("false", (float)Math.Log(1 - trueProbability)),
                    ]
                ),
                OpenAI.Chat.OpenAIChatModelFactory.ChatTokenLogProbabilityDetails(token: "}", logProbability: 0f),
            ]
        );
#pragma warning restore OPENAI001
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, text)) { RawRepresentation = completion };
    }

    [Fact]
    public async Task WhenProviderReturnsLogprobs_StoreVerdictConfidence()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var client = Substitute.For<IChatClient>();
        client
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(ResponseWithLogprobs(TrueResponse, trueProbability: 0.8));
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), CreateBuilder(client));

        // Act
        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Verdict.ShouldBe("True");
        item.Confidence!.Value.ShouldBe(0.8, 1e-6);
        (await context.JudgeRuns.SingleAsync()).ResultsJson.ShouldContain("\"Confidence\":0.8");
    }

    [Fact]
    public async Task WhenJudging_RequestLogprobsForTheVerdict()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert
        await client
            .Received(1)
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Is<ChatOptions?>(o =>
                    o != null
                    && o.ResponseFormat is ChatResponseFormatJson
                    && o.RawRepresentationFactory != null
                    && o.RawRepresentationFactory(client) is OpenAI.Chat.ChatCompletionOptions
                    && ((OpenAI.Chat.ChatCompletionOptions)o.RawRepresentationFactory(client)!).IncludeLogProbabilities == true
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task WhenProviderReturnsNoLogprobs_StoreNullConfidence()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Success");
        item.Confidence.ShouldBeNull();
    }

    [Fact]
    public async Task WhenProviderRejectsLogprobs_RetryWithoutThemAndStillJudge()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var client = Substitute.For<IChatClient>();
        client
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Is<ChatOptions?>(o => o != null && o.RawRepresentationFactory != null),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new HttpRequestException("logprobs not supported", null, System.Net.HttpStatusCode.BadRequest));
        client
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Is<ChatOptions?>(o => o != null && o.RawRepresentationFactory == null),
                Arg.Any<CancellationToken>()
            )
            .Returns(new ChatResponse(new ChatMessage(ChatRole.Assistant, FalseResponse)));
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), CreateBuilder(client));

        // Act
        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("False");
        item.Confidence.ShouldBeNull();
        await client
            .Received(2)
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WhenLlmFailsForAnotherReason_DoNotRetry()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateThrowingChatClient();
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        var result = await handler.Handle(CreateRequest(_traceId1), CancellationToken.None);

        // Assert
        result.Value!.Results.Single().Single().Status.ShouldBe("Error");
        await client
            .Received(1)
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>());
    }

    // ---- Consistency ----

    private static JudgeTracesForAxialCodeRequest ConsistencyRequest() =>
        CreateRequest(_traceId1) with { IsEvaluation = false, CheckConsistency = true };

    private static (IChatClientBuilder Builder, IChatClient Client) CreateChatClientWith(params ChatResponse[] responses)
    {
        var client = Substitute.For<IChatClient>();
        var queue = new Queue<ChatResponse>(responses);
        client
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                lock (queue)
                {
                    return queue.Dequeue();
                }
            });

        return (CreateBuilder(client), client);
    }

    private static ChatResponse Plain(string text) => new(new ChatMessage(ChatRole.Assistant, text));

    [Fact]
    public async Task WhenCheckingConsistency_JudgeFiveTimesAndScoreTheMajority()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(FalseResponse, TrueResponse, TrueResponse, TrueResponse, TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        var result = await handler.Handle(ConsistencyRequest(), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("True");
        item.Reasoning.ShouldBe("The trace shows it.");
        item.Consistency.ShouldBe(80);
        item.IsTie.ShouldBeFalse();
        item.Repetitions!.Select(r => r.Verdict).ShouldBe(["False", "True", "True", "True", "True"]);
        await client
            .Received(JudgeConsistency.Repetitions)
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>());
        (await context.JudgeRuns.SingleAsync()).ResultsJson.ShouldContain("\"Consistency\":80");
    }

    [Fact]
    public async Task WhenEveryRepetitionSaysFalse_ScoreFullConsistency()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(FalseResponse, FalseResponse, FalseResponse, FalseResponse, FalseResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        var result = await handler.Handle(ConsistencyRequest(), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Verdict.ShouldBe("False");
        item.Consistency.ShouldBe(100);
    }

    [Fact]
    public async Task WhenRepetitionsTie_Score50AndKeepTheFirstVerdict()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClient(FalseResponse, "not json", TrueResponse, FalseResponse, TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        var result = await handler.Handle(ConsistencyRequest(), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Success");
        item.Verdict.ShouldBe("False");
        item.IsTie.ShouldBeTrue();
        item.Consistency.ShouldBe(50);
        item.Repetitions![1].Status.ShouldBe("Error");
    }

    [Fact]
    public async Task WhenEveryRepetitionFails_StoreErrorWithTheRepetitions()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateThrowingChatClient();
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        var result = await handler.Handle(ConsistencyRequest(), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Error");
        item.Error.ShouldBe(ErrorCode.LlmError.ToString());
        item.Consistency.ShouldBeNull();
        item.Repetitions!.Count.ShouldBe(JudgeConsistency.Repetitions);
        (await context.JudgeRuns.SingleAsync()).FailedCount.ShouldBe(1);
    }

    [Fact]
    public async Task WhenCheckingConsistency_AverageTheConfidenceOfTheAgreeingRepetitions()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, _) = CreateChatClientWith(
            ResponseWithLogprobs(TrueResponse, trueProbability: 0.9),
            Plain(FalseResponse),
            ResponseWithLogprobs(TrueResponse, trueProbability: 0.7),
            Plain(TrueResponse), // no log probabilities: left out of the average
            Plain(FalseResponse)
        );
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        var result = await handler.Handle(ConsistencyRequest(), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Verdict.ShouldBe("True");
        item.Consistency.ShouldBe(60);
        item.Confidence!.Value.ShouldBe(0.8, 1e-6);
    }

    [Fact]
    public async Task WhenNotCheckingConsistency_JudgeOnceWithoutRepetitions()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        var result = await handler.Handle(CreateRequest(_traceId1) with { IsEvaluation = false }, CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Consistency.ShouldBeNull();
        item.Repetitions.ShouldBeNull();
        await client
            .Received(1)
            .GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void Validator_AllowsConsistencyOnlyWhenTesting(bool isEvaluation, bool checkConsistency, bool valid)
    {
        var request = CreateRequest(_traceId1) with { IsEvaluation = isEvaluation, CheckConsistency = checkConsistency };

        new JudgeTracesForAxialCodeRequestValidator().Validate(request).IsValid.ShouldBe(valid);
    }

    // ---- Self-hosted LLM: error reasons and temperature ----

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
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), CreateBuilder(client));

        // Act
        var result = await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        var item = result.Value!.Results.Single().Single();
        item.Status.ShouldBe("Error");
        item.Error.ShouldBe(reason.ToString());
    }

    [Fact]
    public async Task WhenJudging_UseALowTemperatureForStableVerdicts()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        // Assert
        await client
            .Received(1)
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Is<ChatOptions?>(o => o != null && o.Temperature <= 0.2f),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task WhenJudging_AskForTheVerdictBeforeTheReasoning()
    {
        // The confidence is the verdict token's probability; it only shows the model's doubt when the verdict
        // is generated before the reasoning that justifies it.
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        await handler.Handle(CreateRequest(traceId: _traceId1), CancellationToken.None);

        await client
            .Received(1)
            .GetResponseAsync(
                Arg.Is<IEnumerable<ChatMessage>>(m =>
                    m.Single().Text.Contains("{\"result\": true or false, \"reasoning\":")
                ),
                Arg.Is<ChatOptions?>(o =>
                    o != null
                    && o.ResponseFormat is ChatResponseFormatJson
                    && ((ChatResponseFormatJson)o.ResponseFormat).Schema!.Value.GetRawText().IndexOf("\"result\"")
                        < ((ChatResponseFormatJson)o.ResponseFormat).Schema!.Value.GetRawText().IndexOf("\"reasoning\"")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task WhenCheckingConsistency_UseTheModelsDefaultTemperatureSoRepetitionsCanDiffer()
    {
        // Arrange
        await using var context = new JudgeDbContext(CreateOptions());
        var (builder, client) = CreateChatClient(TrueResponse, TrueResponse, TrueResponse, TrueResponse, TrueResponse);
        var handler = new JudgeTracesForAxialCodeHandler(context, CreateMediator(), builder);

        // Act
        await handler.Handle(ConsistencyRequest(), CancellationToken.None);

        // Assert
        await client
            .Received(JudgeConsistency.Repetitions)
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Is<ChatOptions?>(o => o != null && o.Temperature == null),
                Arg.Any<CancellationToken>()
            );
    }
}
