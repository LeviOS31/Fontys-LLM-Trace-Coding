using Mediator;
using Shared;

namespace Projects.Contracts.Features.GetOutputSafetyReviewEnabled;

public sealed record GetOutputSafetyReviewEnabledQuery : IRequest<Result<bool>>
{
    public Guid ProjectId { get; init; }
    public Guid UserId { get; init; }
}