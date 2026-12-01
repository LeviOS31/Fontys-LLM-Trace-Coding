using Judge.Data;
using Judge.Features.EditJudgedTraceFeedback;
using Mediator;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shared;
using Shouldly;

namespace Judge.Tests.Features.EditJudgedTraceFeedback;

public class EditJudgedTraceFeedbackHandlerTests
{
    private static readonly Guid _feedbackId = Guid.NewGuid();
    private static readonly Guid _runId = Guid.NewGuid();
    private static readonly Guid _traceId = Guid.NewGuid();
    private static readonly Guid _collectionId = Guid.NewGuid();

    private static DbContextOptions<JudgeDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<JudgeDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    private static async Task<JudgeDbContext> CreateContext()
    {
        var context = new JudgeDbContext(CreateOptions());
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
        context.JudgeTraceFeedbacks.Add(
            new()
            {
                FeedbackId = _feedbackId,
                JudgeRunId = _runId,
                JudgeTemplateId = Guid.NewGuid(),
                TraceId = _traceId,
                VerdictFeedback = false,
                ReasoningFeedback = true,
                ReasoningFeedbackText = "Original feedback",
                judgeRun = null!,
            }
        );
        await context.SaveChangesAsync();
        return context;
    }

    private static EditJudgedTraceFeedbackRequest CreateRequest(
        Guid? feedbackId = null,
        Guid? traceId = null,
        Guid? runId = null
    ) =>
        new()
        {
            JudgedTraceFeedbackId = feedbackId ?? _feedbackId,
            TraceId = traceId ?? _traceId,
            JudgeRunId = runId ?? _runId,
            VerdictFeedback = true,
            ReasoningFeedback = false,
            ReasoningFeedbackText = "Updated feedback",
        };

    [Fact]
    public async Task WhenFeedbackMatchesAllIdentifiers_UpdatesAndReturnsFeedback()
    {
        await using var context = await CreateContext();
        var handler = new EditJudgedTraceFeedbackHandler(context, Substitute.For<IMediator>());

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value!.JudgedTraceId.ShouldBe(_feedbackId);
        result.Value.VerdictFeedback.ShouldBeTrue();
        result.Value.ReasoningFeedback.ShouldBeFalse();
        result.Value.ReasoningFeedbackText.ShouldBe("Updated feedback");

        var savedFeedback = await context.JudgeTraceFeedbacks.SingleAsync();
        savedFeedback.VerdictFeedback.ShouldBeTrue();
        savedFeedback.ReasoningFeedback.ShouldBeFalse();
        savedFeedback.ReasoningFeedbackText.ShouldBe("Updated feedback");
    }

    [Theory]
    [InlineData("feedback")]
    [InlineData("trace")]
    [InlineData("run")]
    public async Task WhenAnIdentifierDoesNotMatch_ReturnsNotFoundWithoutUpdating(string identifier)
    {
        await using var context = await CreateContext();
        var request = identifier switch
        {
            "feedback" => CreateRequest(feedbackId: Guid.NewGuid()),
            "trace" => CreateRequest(traceId: Guid.NewGuid()),
            "run" => CreateRequest(runId: Guid.NewGuid()),
            _ => throw new ArgumentOutOfRangeException(nameof(identifier)),
        };
        var handler = new EditJudgedTraceFeedbackHandler(context, Substitute.For<IMediator>());

        var result = await handler.Handle(request, CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
        var unchangedFeedback = await context.JudgeTraceFeedbacks.SingleAsync();
        unchangedFeedback.VerdictFeedback.ShouldBeFalse();
        unchangedFeedback.ReasoningFeedback.ShouldBeTrue();
        unchangedFeedback.ReasoningFeedbackText.ShouldBe("Original feedback");
    }

    [Fact]
    public async Task WhenDatabaseIsUnavailable_ReturnsDatabaseError()
    {
        var context = new JudgeDbContext(CreateOptions());
        await context.DisposeAsync();
        var handler = new EditJudgedTraceFeedbackHandler(context, Substitute.For<IMediator>());

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.DatabaseError);
    }
}
