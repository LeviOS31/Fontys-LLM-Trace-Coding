using System.Data.Common;
using Judge.Data;
using Judge.Data.Models;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Shared;
using Traces.Contracts.Features.GetTrace;

namespace Judge.Features.ReviewUploadedTrace;

public sealed class ReviewUploadedTraceHandler
    : IRequestHandler<ReviewUploadedTraceRequest, Result<ReviewUploadedTraceResponse>>
{
    private static readonly ILogger Logger = Log.ForContext<ReviewUploadedTraceHandler>();
    private readonly JudgeDbContext _dbContext;
    private readonly IMediator _mediator;

    public ReviewUploadedTraceHandler(JudgeDbContext dbContext, IMediator mediator)
    {
        _dbContext = dbContext;
        _mediator = mediator;
    }

    public async ValueTask<Result<ReviewUploadedTraceResponse>> Handle(
        ReviewUploadedTraceRequest request,
        CancellationToken cancellationToken
    )
    {
        var traceResult = await _mediator.Send(
            new GetTraceQuery
            {
                TraceId = request.TraceId,
                ProjectId = request.ProjectId,
                ProjectVersionId = request.ProjectVersionId,
                UserId = request.UserId,
            },
            cancellationToken
        );

        if (!traceResult.IsSuccess)
        {
            return traceResult.ErrorCode;
        }

        if (
            traceResult.Value.TraceCollectionId != request.TraceCollectionId
            || !traceResult.Value.IsJudgeOnly
        )
        {
            return ErrorCode.EntityNotFound;
        }

        try
        {
            var review = await _dbContext.UploadedTraceReviews.FirstOrDefaultAsync(
                item =>
                    item.TraceCollectionId == request.TraceCollectionId
                    && item.TraceId == request.TraceId
                    && item.ProjectVersionId == request.ProjectVersionId,
                cancellationToken
            );

            if (review is null)
            {
                review = new UploadedTraceReview
                {
                    UploadedTraceReviewId = Guid.NewGuid(),
                    ProjectVersionId = request.ProjectVersionId,
                    TraceCollectionId = request.TraceCollectionId,
                    TraceId = request.TraceId,
                    IsAcceptable = request.IsAcceptable,
                    Notes = request.Notes,
                    ReviewedAt = DateTimeOffset.UtcNow,
                };
                _dbContext.UploadedTraceReviews.Add(review);
            }
            else
            {
                review.IsAcceptable = request.IsAcceptable;
                review.Notes = request.Notes;
                review.ReviewedAt = DateTimeOffset.UtcNow;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            return new ReviewUploadedTraceResponse
            {
                TraceId = review.TraceId,
                IsAcceptable = review.IsAcceptable,
                Notes = review.Notes,
                ReviewedAt = review.ReviewedAt,
            };
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
        {
            Logger.Error(
                ex,
                "Failed to save review for trace {TraceId} in collection {TraceCollectionId}",
                request.TraceId,
                request.TraceCollectionId
            );
            return ErrorCode.DatabaseError;
        }
    }
}
