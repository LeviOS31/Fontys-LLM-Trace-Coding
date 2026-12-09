using FluentValidation;
using Mediator;
using Shared;

namespace Judge.Features.SetJudgedTraceFeedback
{
    public class SetJudgedTraceFeedbackRequest : IRequest<Result<SetJudgedTraceFeedbackResponse>>
    {
        public required Guid UserId { get; init; }
        public required Guid ProjectId { get; init; }
        public required Guid ProjectVersionId { get; init; }
        public required Guid JudgeRunId { get; init; }
        public required Guid JudgeTemplateId { get; init; }
        public required Guid TraceId { get; init; }
        public required bool VerdictFeedback { get; init; }
        public required bool ReasoningFeedback { get; init; }
        public required string ReasoningFeedbackText { get; init; }
    }

    public sealed class SetJudgedTraceFeedbackRequestValidator : AbstractValidator<SetJudgedTraceFeedbackRequest>
    {
        public SetJudgedTraceFeedbackRequestValidator()
        {
            RuleFor(x => x.UserId).NotEmpty();
            RuleFor(x => x.JudgeRunId).NotEmpty();
            RuleFor(x => x.JudgeTemplateId).NotEmpty();
            RuleFor(x => x.TraceId).NotEmpty();
            RuleFor(x => x.ReasoningFeedbackText).NotEmpty();
        }
    }
}
