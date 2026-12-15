using Judge.Data;
using Judge.Features.SetJudgedTraceFeedback;
using JudgeTemplates.Contracts.Features.InternalGetJudgeTemplates;
using Mediator;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Projects.Contracts.Features.GetAllProjectVersions;
using Shared;
using Shouldly;
using Traces.Contracts.Features.GetTrace;

namespace Judge.Tests.Features.SetJudgedTraceFeedback;

public class SetJudgedTraceFeedbackHandlerTests
{
    private static readonly Guid _runId = Guid.NewGuid();
    private static readonly Guid _collectionId = Guid.NewGuid();
    private static readonly Guid _projectId = Guid.NewGuid();
    private static readonly Guid _versionId = Guid.NewGuid();
    private static readonly Guid _userId = Guid.NewGuid();
    private static readonly Guid _traceId = Guid.NewGuid();
    private static readonly Guid _templateId = Guid.NewGuid();

    private static DbContextOptions<JudgeDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<JudgeDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    private static async Task<JudgeDbContext> CreateContext(bool includeRun = true)
    {
        var context = new JudgeDbContext(CreateOptions());
        if (includeRun)
        {
            context.JudgeRuns.Add(
                new()
                {
                    JudgeRunId = _runId,
                    JudgeCollectionId = _collectionId,
                    ResultsJson = "[]",
                    CreatedAt = DateTimeOffset.UtcNow,
                    TotalCount = 0,
                    TrueCount = 0,
                    FalseCount = 0,
                    FailedCount = 0,
                }
            );
            await context.SaveChangesAsync();
        }

        return context;
    }

    private static IMediator CreateMediator(
        Result<GetTraceResponse>? traceResult = null,
        Result<InternalGetJudgeTemplatesResponse>? templateResult = null
    )
    {
        var mediator = Substitute.For<IMediator>();
        mediator
            .Send(Arg.Any<GetTraceQuery>(), Arg.Any<CancellationToken>())
            .Returns(
                traceResult
                    ?? new GetTraceResponse
                    {
                        TraceId = _traceId,
                        TraceCollectionId = Guid.NewGuid(),
                        IsJudgeOnly = true,
                        CollectionName = "Traces",
                        CollectionCreatedAt = DateTime.UtcNow,
                        TraceResources = [],
                        TraceScopes = [],
                    }
            );
        mediator
            .Send(Arg.Any<InternalGetJudgeTemplatesRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                templateResult
                    ?? new InternalGetJudgeTemplatesResponse
                    {
                        JudgeTemplates =
                        [
                            new()
                            {
                                JudgeTemplateId = _templateId,
                                Name = "Test template",
                                Content = "Template",
                                IsDeprecated = false,
                                VersionNumber = 1,
                            },
                        ],
                    }
            );
        return mediator;
    }

    private static SetJudgedTraceFeedbackRequest CreateRequest() =>
        new()
        {
            UserId = _userId,
            ProjectId = _projectId,
            ProjectVersionId = _versionId,
            JudgeRunId = _runId,
            JudgeTemplateId = _templateId,
            TraceId = _traceId,
            VerdictFeedback = true,
            ReasoningFeedback = false,
            ReasoningFeedbackText = "Useful feedback",
        };

    [Fact]
    public async Task WhenRunAndExternalEntitiesExist_SavesFeedback()
    {
        await using var context = await CreateContext();
        var mediator = CreateMediator();
        var handler = new SetJudgedTraceFeedbackHandler(context, mediator);

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value!.JudgedTraceFeedbackId.ShouldNotBe(Guid.Empty);
        var feedback = await context.JudgeTraceFeedbacks.SingleAsync();
        feedback.FeedbackId.ShouldBe(result.Value.JudgedTraceFeedbackId);
        feedback.TraceId.ShouldBe(_traceId);
        feedback.VerdictFeedback.ShouldBeTrue();
        feedback.ReasoningFeedback.ShouldBeFalse();
        feedback.ReasoningFeedbackText.ShouldBe("Useful feedback");
    }

    [Fact]
    public async Task WhenRunDoesNotExist_ReturnsNotFoundWithoutCallingMediator()
    {
        await using var context = await CreateContext(includeRun: false);
        var mediator = CreateMediator();
        var handler = new SetJudgedTraceFeedbackHandler(context, mediator);

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
        await mediator.DidNotReceive().Send(Arg.Any<GetTraceQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WhenTraceLookupFails_ReturnsMediatorError()
    {
        await using var context = await CreateContext();
        var handler = new SetJudgedTraceFeedbackHandler(
            context,
            CreateMediator(traceResult: ErrorCode.EntityNotFound)
        );

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
        (await context.JudgeTraceFeedbacks.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task WhenTemplateLookupFails_ReturnsMediatorError()
    {
        await using var context = await CreateContext();
        var handler = new SetJudgedTraceFeedbackHandler(
            context,
            CreateMediator(templateResult: ErrorCode.EntityNotFound)
        );

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
        (await context.JudgeTraceFeedbacks.CountAsync()).ShouldBe(0);
    }
}
