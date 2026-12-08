using FluentValidation;
using Mediator;
using Shared;

namespace Judge.Features.GetJudgedTraceFeedback
{
    public class GetJudgedTraceFeedbackRequest : IRequest<Result<GetJudgedTraceFeedbackResponse>>
    {
        public Guid? FeedbackId { get; init; }
        public Guid? TraceId { get; init; }
        public required Guid JudgeRunId { get; init; }
    }

    public sealed class GetJudgedTraceFeedbackRequestValidator : AbstractValidator<GetJudgedTraceFeedbackRequest>
    {
        public GetJudgedTraceFeedbackRequestValidator()
        {
            RuleFor(x => x)
                .Must(x => x.FeedbackId.HasValue || x.TraceId.HasValue)
                .WithMessage("Either FeedbackId or TraceId must be provided.");
            RuleFor(x => x.JudgeRunId).NotEmpty();
        }
    }
}
