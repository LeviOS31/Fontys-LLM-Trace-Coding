using FluentValidation;
using Mediator;
using Shared;

namespace Traces.Features.UpdateConnectedAssessmentCriteria
{
    public class UpdateConnectedAssessmentCriteriaRequest : IRequest<Result<UpdateConnectedAssessmentCriteriaResponse>>
    {
        public required Guid TraceId { get; init; }
        public required IEnumerable<Guid> ConnectedAssessmentCriteria { get; init; }
        public required Guid UserId { get; init; }
        public required Guid ProjectId { get; init; }
        public required Guid VersionId { get; init; }
    }

    public sealed class UpdateConnectedAssessmentCriteriaRequestValidator : AbstractValidator<UpdateConnectedAssessmentCriteriaRequest>
    {
        public UpdateConnectedAssessmentCriteriaRequestValidator()
        {
            RuleFor(x => x.TraceId).NotEmpty();
            RuleFor(x => x.ConnectedAssessmentCriteria).NotNull();
            RuleFor(x => x.UserId).NotEmpty();
            RuleFor(x => x.ProjectId).NotEmpty();
            RuleFor(x => x.VersionId).NotEmpty();
        }
    }
}
