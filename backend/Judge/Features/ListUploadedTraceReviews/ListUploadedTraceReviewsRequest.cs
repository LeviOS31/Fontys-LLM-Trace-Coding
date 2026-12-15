using Mediator;
using Shared;

namespace Judge.Features.ListUploadedTraceReviews;

public record ListUploadedTraceReviewsRequest : IRequest<Result<ListUploadedTraceReviewsResponse>>
{
    public required Guid ProjectId { get; init; }
    public required Guid ProjectVersionId { get; init; }
    public required Guid TraceCollectionId { get; init; }
}

public record ListUploadedTraceReviewsResponse
{
    public required IReadOnlyList<UploadedTraceReviewItem> Reviews { get; init; }
}

public record UploadedTraceReviewItem
{
    public required Guid TraceId { get; init; }
    public required bool IsAcceptable { get; init; }
    public required string Notes { get; init; }
    public required DateTimeOffset ReviewedAt { get; init; }
}
