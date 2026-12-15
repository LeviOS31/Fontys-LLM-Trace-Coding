using FluentValidation;
using Mediator;
using Shared;

namespace Judge.Features.ReviewUploadedTrace;

public record ReviewUploadedTraceRequest : IRequest<Result<ReviewUploadedTraceResponse>>
{
    public required Guid UserId { get; init; }
    public required Guid ProjectId { get; init; }
    public required Guid ProjectVersionId { get; init; }
    public required Guid TraceCollectionId { get; init; }
    public required Guid TraceId { get; init; }
    public required bool IsAcceptable { get; init; }
    public required string Notes { get; init; }
}

public sealed class ReviewUploadedTraceRequestValidator : AbstractValidator<ReviewUploadedTraceRequest>
{
    public ReviewUploadedTraceRequestValidator()
    {
        RuleFor(request => request.UserId).NotEmpty();
        RuleFor(request => request.ProjectId).NotEmpty();
        RuleFor(request => request.ProjectVersionId).NotEmpty();
        RuleFor(request => request.TraceCollectionId).NotEmpty();
        RuleFor(request => request.TraceId).NotEmpty();
        RuleFor(request => request.Notes)
            .Must(notes => !string.IsNullOrWhiteSpace(notes))
            .MaximumLength(4000);
    }
}

public record ReviewUploadedTraceResponse
{
    public required Guid TraceId { get; init; }
    public required bool IsAcceptable { get; init; }
    public required string Notes { get; init; }
    public required DateTimeOffset ReviewedAt { get; init; }
}
