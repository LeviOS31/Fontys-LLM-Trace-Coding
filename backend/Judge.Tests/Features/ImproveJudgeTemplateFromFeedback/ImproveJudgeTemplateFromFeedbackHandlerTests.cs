using System.Text.Json;
using Judge.Data;
using Judge.Data.Models;
using Judge.Features.ImproveJudgeTemplateFromFeedback;
using Judge.Features.JudgeTracesForAxialCode;
using JudgeTemplates.Contracts.Features.InternalGetJudgeTemplates;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using NSubstitute;
using Settings.Contracts.Features.GetLlmConfig;
using Shared;
using Shared.Interfaces;
using Shouldly;

namespace Judge.Tests.Features.ImproveJudgeTemplateFromFeedback;

public sealed class ImproveJudgeTemplateFromFeedbackHandlerTests
{
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly Guid ProjectVersionId = Guid.NewGuid();
    private static readonly Guid CollectionId = Guid.NewGuid();
    private static readonly Guid RunId = Guid.NewGuid();
    private static readonly Guid TemplateId = Guid.NewGuid();
    private static readonly Guid TraceId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private const string ExistingTemplate =
        "Judge prompt\r\n\r\nJudging Guidelines:\r\n- Original guideline\r\n\r\nScoring rubric:\r\n- Existing rubric\r\n\r\nOutput format";

    [Fact]
    public async Task WithSavedFeedback_GeneratesSummaryAndProposedTemplateFromReviewAndRunResult()
    {
        await using var context = new JudgeDbContext(
            new DbContextOptionsBuilder<JudgeDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options
        );
        var collection = new JudgeCollection
        {
            JudgeCollectionId = CollectionId,
            ProjectVersionId = ProjectVersionId,
            Name = "evaluation",
            CreatedAt = DateTimeOffset.UtcNow,
            IsEvaluation = true,
        };
        var run = new JudgeRun
        {
            JudgeRunId = RunId,
            JudgeCollectionId = CollectionId,
            JudgeCollection = collection,
            judgedTraceFeedbacks = new List<JudgedTraceFeedback>(),
            ResultsJson = JsonSerializer.Serialize(
                new[]
                {
                    new TraceJudgeResultViewModel
                    {
                        TraceId = TraceId,
                        JudgeTemplateId = TemplateId,
                        Status = "Success",
                        Verdict = "True",
                        Reasoning = "The assistant followed the behavior.",
                    },
                }
            ),
            CreatedAt = DateTimeOffset.UtcNow,
            TotalCount = 1,
            TrueCount = 1,
            FalseCount = 0,
            FailedCount = 0,
        };
        var feedback = new JudgedTraceFeedback
        {
            FeedbackId = Guid.NewGuid(),
            JudgeRunId = RunId,
            judgeRun = run,
            JudgeTemplateId = TemplateId,
            TraceId = TraceId,
            VerdictFeedback = false,
            ReasoningFeedback = false,
            ReasoningFeedbackText = "The response only partially follows the behavior.",
        };
        collection.judgeRuns.Add(run);
        run.judgedTraceFeedbacks.Add(feedback);
        context.JudgeCollections.Add(collection);
        context.JudgeRuns.Add(run);
        context.JudgeTraceFeedbacks.Add(feedback);
        await context.SaveChangesAsync();

        const string llmResponse =
            """{"guidelineSummary":"Require all behavior criteria.","additionalGuidelines":["Consider partial compliance explicitly."]}""";
        var client = Substitute.For<IChatClient>();
        string? submittedPrompt = null;
        client
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                submittedPrompt = call.Arg<IEnumerable<ChatMessage>>().Single().Text;
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, llmResponse));
            });

        var mediator = Substitute.For<IMediator>();
        mediator
            .Send(Arg.Any<InternalGetJudgeTemplatesRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                new InternalGetJudgeTemplatesResponse
                {
                    JudgeTemplates =
                    [
                        new JudgeTemplateViewModel
                        {
                            JudgeTemplateId = TemplateId,
                            Name = "Test template",
                            Content = ExistingTemplate,
                            IsDeprecated = false,
                            VersionNumber = 1,
                        },
                    ],
                }
            );
        mediator
            .Send(Arg.Any<GetLlmConfigQuery>(), Arg.Any<CancellationToken>())
            .Returns(
                new GetLlmConfigResponse
                {
                    ProviderName = "ollama",
                    Endpoint = new Uri("http://localhost"),
                    ModelName = "test",
                    ApiKey = null,
                }
            );

        var handler = new ImproveJudgeTemplateFromFeedbackHandler(
            context,
            mediator,
            new TestChatClientBuilder(client)
        );

        var result = await handler.Handle(
            new ImproveJudgeTemplateFromFeedbackRequest
            {
                UserId = UserId,
                ProjectId = ProjectId,
                ProjectVersionId = ProjectVersionId,
                JudgeCollectionId = CollectionId,
                JudgeRunId = RunId,
                JudgeTemplateId = TemplateId,
            },
            CancellationToken.None
        );

        result.IsSuccess.ShouldBeTrue();
        result.Value!.GuidelineSummary.ShouldBe("Require all behavior criteria.");
        result.Value.OriginalTemplateContent.ShouldBe(ExistingTemplate);
        result.Value.ProposedTemplateContent.ShouldBe(
            "Judge prompt\r\n\r\nJudging Guidelines:\r\n- Original guideline\r\n- Consider partial compliance explicitly.\r\n\r\nScoring rubric:\r\n- Existing rubric\r\n\r\nOutput format"
        );
        var actualPrompt = submittedPrompt ?? throw new InvalidOperationException("LLM prompt was not submitted.");
        actualPrompt.ShouldContain("- Original guideline");
        actualPrompt.ShouldNotContain("Judge prompt");
        actualPrompt.ShouldContain("The response only partially follows the behavior.");
        actualPrompt.ShouldContain("The assistant followed the behavior.");
        actualPrompt.ShouldContain("\"verdictAccepted\":false");
    }

    [Fact]
    public async Task WithoutEvaluations_ReturnsNotFoundWithoutCallingLlm()
    {
        await using var context = new JudgeDbContext(
            new DbContextOptionsBuilder<JudgeDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options
        );
        var collection = new JudgeCollection
        {
            JudgeCollectionId = CollectionId,
            ProjectVersionId = ProjectVersionId,
            Name = "evaluation",
            CreatedAt = DateTimeOffset.UtcNow,
            IsEvaluation = true,
        };
        var run = new JudgeRun
        {
            JudgeRunId = RunId,
            JudgeCollectionId = CollectionId,
            JudgeCollection = collection,
            judgedTraceFeedbacks = new List<JudgedTraceFeedback>(),
            ResultsJson = "[]",
            CreatedAt = DateTimeOffset.UtcNow,
            TotalCount = 0,
            TrueCount = 0,
            FalseCount = 0,
            FailedCount = 0,
        };
        collection.judgeRuns.Add(run);
        context.JudgeCollections.Add(collection);
        context.JudgeRuns.Add(run);
        await context.SaveChangesAsync();

        var mediator = Substitute.For<IMediator>();
        mediator
            .Send(Arg.Any<InternalGetJudgeTemplatesRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                new InternalGetJudgeTemplatesResponse
                {
                    JudgeTemplates =
                    [
                        new JudgeTemplateViewModel
                        {
                            JudgeTemplateId = TemplateId,
                            Name = "Test template",
                            Content = ExistingTemplate,
                            IsDeprecated = false,
                            VersionNumber = 1,
                        },
                    ],
                }
            );
        var client = Substitute.For<IChatClient>();
        var handler = new ImproveJudgeTemplateFromFeedbackHandler(
            context,
            mediator,
            new TestChatClientBuilder(client)
        );

        var result = await handler.Handle(
            new ImproveJudgeTemplateFromFeedbackRequest
            {
                UserId = UserId,
                ProjectId = ProjectId,
                ProjectVersionId = ProjectVersionId,
                JudgeCollectionId = CollectionId,
                JudgeRunId = RunId,
                JudgeTemplateId = TemplateId,
            },
            CancellationToken.None
        );

        result.IsError.ShouldBeTrue();
        await client
            .DidNotReceive()
            .GetResponseAsync(
                Arg.Any<IEnumerable<ChatMessage>>(),
                Arg.Any<ChatOptions?>(),
                Arg.Any<CancellationToken>()
            );
    }

    private sealed class TestChatClientBuilder(IChatClient client) : IChatClientBuilder
    {
        public IChatClientBuilder WithProvider(string? provider) => this;
        public IChatClientBuilder WithEndpoint(Uri? endpoint) => this;
        public IChatClientBuilder WithModel(string? model) => this;
        public IChatClientBuilder WithApiKey(string? apiKey) => this;
        public Result<IChatClient> Build() => new TestDelegatingChatClient(client);
    }

    private sealed class TestDelegatingChatClient(IChatClient inner) : DelegatingChatClient(inner);
}
