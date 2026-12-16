using Judge.Data;
using Judge.Features.ReviewUploadedTrace;
using Mediator;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shared;
using Shouldly;
using Traces.Contracts.Features.GetTrace;

namespace Judge.Tests.Features.ReviewUploadedTrace;

public class ReviewUploadedTraceHandlerTests
{
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly Guid VersionId = Guid.NewGuid();
    private static readonly Guid CollectionId = Guid.NewGuid();
    private static readonly Guid TraceId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private static DbContextOptions<JudgeDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<JudgeDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

    private static IMediator CreateMediator(bool isJudgeOnly, Guid? collectionId = null)
    {
        var mediator = Substitute.For<IMediator>();
        mediator
            .Send(Arg.Any<GetTraceQuery>(), Arg.Any<CancellationToken>())
            .Returns(
                new GetTraceResponse
                {
                    TraceId = TraceId,
                    TraceCollectionId = collectionId ?? CollectionId,
                    IsJudgeOnly = isJudgeOnly,
                    CollectionName = "Uploaded test traces",
                    CollectionCreatedAt = DateTime.UtcNow,
                    TraceResources = [],
                    TraceScopes = [],
                }
            );
        return mediator;
    }

    private static ReviewUploadedTraceRequest CreateRequest(bool isAcceptable = true, string notes = "Reviewed") =>
        new()
        {
            UserId = UserId,
            ProjectId = ProjectId,
            ProjectVersionId = VersionId,
            TraceCollectionId = CollectionId,
            TraceId = TraceId,
            IsAcceptable = isAcceptable,
            Notes = notes,
        };

    [Fact]
    public async Task WhenTraceIsNotFromAJudgeOnlyCollection_ReturnsNotFound()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var handler = new ReviewUploadedTraceHandler(context, CreateMediator(isJudgeOnly: false));

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
        (await context.UploadedTraceReviews.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task WhenReviewIsSubmittedAgain_UpdatesTheExistingCollectionTraceReview()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var handler = new ReviewUploadedTraceHandler(context, CreateMediator(isJudgeOnly: true));

        var firstResult = await handler.Handle(CreateRequest(), CancellationToken.None);
        var updatedResult = await handler.Handle(
            CreateRequest(isAcceptable: false, notes: "Updated assessment"),
            CancellationToken.None
        );

        firstResult.IsSuccess.ShouldBeTrue();
        updatedResult.IsSuccess.ShouldBeTrue();
        updatedResult.Value!.IsAcceptable.ShouldBeFalse();
        updatedResult.Value.Notes.ShouldBe("Updated assessment");
        (await context.UploadedTraceReviews.CountAsync()).ShouldBe(1);
        (await context.UploadedTraceReviews.SingleAsync()).Notes.ShouldBe("Updated assessment");
    }
}
