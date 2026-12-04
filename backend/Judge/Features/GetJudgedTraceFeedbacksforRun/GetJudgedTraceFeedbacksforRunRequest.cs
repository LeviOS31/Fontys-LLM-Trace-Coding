using FluentValidation;
using Mediator;
using Shared;

namespace Judge.Features.GetJudgedTraceFeedbacksforRun
{
    public record GetJudgedTraceFeedbacksforRunRequest : IRequest<Result<GetJudgedTraceFeedbacksforRunResponse>>
    {
        public required Guid RunId { get; init; }
        public required Guid ProjectId { get; init; }
        public required Guid VersionId { get; init; }
    }

    public sealed class GetJudgedTraceFeedbacksforRunRequestValidator: AbstractValidator<GetJudgedTraceFeedbacksforRunRequest>
    {
        public GetJudgedTraceFeedbacksforRunRequestValidator()
        {
            RuleFor(x => x.RunId).NotEmpty();
            RuleFor(x => x.ProjectId).NotEmpty();
            RuleFor(x => x.VersionId).NotEmpty();
        }
    }
}
