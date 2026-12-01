using Judge.Data;
using Judge.Features.GetJudgedTraceFeedback;
using Mediator;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shared;
using Shouldly;

namespace Judge.Tests.Features.GetJudgedTraceFeedback;

public class GetJudgedTraceFeedbackHandlerTests
{
    private static readonly Guid _runId = Guid.NewGuid();
    private static readonly Guid _traceId = Guid.NewGuid();
    private static readonly Guid _feedbackId = Guid.NewGuid();
    private static readonly Guid _collectionId = Guid.NewGuid();

    private static DbContextOptions<JudgeDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<JudgeDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    private static async Task<JudgeDbContext> CreateContext(bool includeFeedback = true, bool includeRun = true)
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
                    FeedbackId = _feedbackId,
                    JudgeRunId = _runId,
                    JudgeTemplateId = Guid.NewGuid(),
                    TraceId = _traceId,
                    VerdictFeedback = true,
                    ReasoningFeedback = false,
                    ReasoningFeedbackText = "Reason",
                    judgeRun = null!,
                }
            );
        }

        await context.SaveChangesAsync();
        return context;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenFeedbackExists_ReturnsFeedbackByIdOrTraceId(bool searchById)
    {
        await using var context = await CreateContext();
        var handler = new GetJudgedTraceFeedbackHandler(context, Substitute.For<IMediator>());

        var result = await handler.Handle(
            new GetJudgedTraceFeedbackRequest
            {
                JudgeRunId = _runId,
                FeedbackId = searchById ? _feedbackId : null,
                TraceId = searchById ? null : _traceId,
            },
            CancellationToken.None
        );

        result.IsSuccess.ShouldBeTrue();
        result.Value!.JudgedTraceFeedbackId.ShouldBe(_feedbackId);
        result.Value.TraceId.ShouldBe(_traceId);
        result.Value.JudgeRunId.ShouldBe(_runId);
        result.Value.ReasoningFeedbackText.ShouldBe("Reason");
    }

    [Fact]
    public async Task WhenFeedbackDoesNotExist_ReturnsNotFound()
    {
        await using var context = await CreateContext(includeFeedback: false);
        var handler = new GetJudgedTraceFeedbackHandler(context, Substitute.For<IMediator>());

        var result = await handler.Handle(
            new GetJudgedTraceFeedbackRequest { JudgeRunId = _runId, FeedbackId = Guid.NewGuid() },
            CancellationToken.None
        );

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
    }

    [Fact]
    public async Task WhenRunDoesNotExist_ReturnsNotFound()
    {
        await using var context = await CreateContext(includeRun: false);
        var handler = new GetJudgedTraceFeedbackHandler(context, Substitute.For<IMediator>());

        var result = await handler.Handle(
            new GetJudgedTraceFeedbackRequest { JudgeRunId = _runId, FeedbackId = _feedbackId },
            CancellationToken.None
        );

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
    }
}
