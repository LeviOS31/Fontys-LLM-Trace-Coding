using System.Data.Common;
using Judge.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Projects.Contracts.Features.GetAllProjectVersions;
using Serilog;
using Shared;

namespace Judge.Features.ListUploadedTraceReviews;

public sealed class ListUploadedTraceReviewsHandler
    : IRequestHandler<ListUploadedTraceReviewsRequest, Result<ListUploadedTraceReviewsResponse>>
{
    private static readonly ILogger Logger = Log.ForContext<ListUploadedTraceReviewsHandler>();
    private readonly JudgeDbContext _dbContext;
    private readonly IMediator _mediator;

    public ListUploadedTraceReviewsHandler(JudgeDbContext dbContext, IMediator mediator)
    {
        _dbContext = dbContext;
        _mediator = mediator;
    }

    public async ValueTask<Result<ListUploadedTraceReviewsResponse>> Handle(
        ListUploadedTraceReviewsRequest request,
        CancellationToken cancellationToken
    )
    {
        var versionsResult = await _mediator.Send(
            new GetAllProjectVersionsQuery { ProjectId = request.ProjectId },
            cancellationToken
        );
        if (!versionsResult.IsSuccess)
        {
            return versionsResult.ErrorCode;
        }

        if (!versionsResult.Value.Versions.Any(version => version.VersionId == request.ProjectVersionId))
        {
            return ErrorCode.EntityNotFound;
        }

        try
        {
            var reviews = await _dbContext.UploadedTraceReviews
                .Where(review =>
                    review.ProjectVersionId == request.ProjectVersionId
                    && review.TraceCollectionId == request.TraceCollectionId
                )
                .OrderBy(review => review.TraceId)
                .Select(review => new UploadedTraceReviewItem
                {
                    TraceId = review.TraceId,
                    IsAcceptable = review.IsAcceptable,
                    Notes = review.Notes,
                    ReviewedAt = review.ReviewedAt,
                })
                .ToListAsync(cancellationToken);

            return new ListUploadedTraceReviewsResponse { Reviews = reviews };
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
        {
            Logger.Error(
                ex,
                "Failed to load reviews for collection {TraceCollectionId}",
                request.TraceCollectionId
            );
            return ErrorCode.DatabaseError;
        }
    }
}
