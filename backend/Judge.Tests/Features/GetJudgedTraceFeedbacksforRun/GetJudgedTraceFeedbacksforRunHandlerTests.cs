using Judge.Data;
using Judge.Features.GetJudgeCollection;
using Judge.Features.GetJudgedTraceFeedback;
using Judge.Features.GetJudgedTraceFeedbacksforRun;
using Mediator;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shared;
using Shouldly;

namespace Judge.Tests.Features.GetJudgedTraceFeedbacksforRun;

public class GetJudgedTraceFeedbacksforRunHandlerTests
{
    private static readonly Guid _runId = Guid.NewGuid();
    private static readonly Guid _collectionId = Guid.NewGuid();
    private static readonly Guid _projectId = Guid.NewGuid();
    private static readonly Guid _versionId = Guid.NewGuid();

    private static DbContextOptions<JudgeDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<JudgeDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    private static async Task<JudgeDbContext> CreateContext(bool includeRun = true, bool includeFeedback = true)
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
        }

        if (includeFeedback)
        {
            context.JudgeTraceFeedbacks.Add(
                new()
                {
                    FeedbackId = Guid.NewGuid(),
                    JudgeRunId = _runId,
                    JudgeTemplateId = Guid.NewGuid(),
                    TraceId = Guid.NewGuid(),
                    VerdictFeedback = true,
                    ReasoningFeedback = true,
                    ReasoningFeedbackText = "Feedback",
                    judgeRun = null!,
                }
            );
        }

        await context.SaveChangesAsync();
        return context;
    }

    private static IMediator CreateMediator(Result<GetJudgeCollectionResponse>? response = null)
    {
        var mediator = Substitute.For<IMediator>();
        mediator
            .Send(Arg.Any<GetJudgeCollectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                response
                    ?? new GetJudgeCollectionResponse
                    {
                        JudgeCollectionId = _collectionId,
                        Name = "Collection",
                        VersionId = _versionId,
                        CreatedAt = DateTimeOffset.UtcNow,
                    }
            );
        return mediator;
    }

    private static GetJudgedTraceFeedbacksforRunRequest CreateRequest() =>
        new() { RunId = _runId, ProjectId = _projectId, VersionId = _versionId };

    [Fact]
    public async Task WhenRunHasFeedback_ReturnsMappedFeedback()
    {
        await using var context = await CreateContext();
        var mediator = CreateMediator();
        var handler = new GetJudgedTraceFeedbacksforRunHandler(context, mediator);

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var feedback = result.Value!.JudgedTraceFeedbacks.Single();
        feedback.JudgeRunId.ShouldBe(_runId);
        feedback.VerdictFeedback.ShouldBeTrue();
        feedback.ReasoningFeedbackText.ShouldBe("Feedback");
        await mediator.Received(1).Send(Arg.Any<GetJudgeCollectionRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WhenRunDoesNotExist_ReturnsNotFound()
    {
        await using var context = await CreateContext(includeRun: false);
        var mediator = CreateMediator();
        var handler = new GetJudgedTraceFeedbacksforRunHandler(context, mediator);

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
        await mediator.DidNotReceive().Send(Arg.Any<GetJudgeCollectionRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WhenRunHasNoFeedback_ReturnsNotFound()
    {
        await using var context = await CreateContext(includeFeedback: false);
        var handler = new GetJudgedTraceFeedbacksforRunHandler(context, CreateMediator());

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
    }
}
