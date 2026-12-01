using FluentValidation;
using Mediator;
using Shared;
using System;
using System.Collections.Generic;
using System.Text;

namespace Judge.Features.EditJudgedTraceFeedback
{
    public record EditJudgedTraceFeedbackRequest : IRequest<Result<EditJudgedTraceFeedbackResponse>>
    {
        public required Guid JudgedTraceFeedbackId { get; init; }
        public required Guid TraceId { get; init; }
        public required Guid JudgeRunId { get; init; }
        public required bool VerdictFeedback { get; init; }
        public required bool ReasoningFeedback { get; init; }
        public required string ReasoningFeedbackText { get; init; }
    }

    public sealed class EditJudgedTraceFeedbackRequestValidator : AbstractValidator<EditJudgedTraceFeedbackRequest>
    {
        public EditJudgedTraceFeedbackRequestValidator()
        {
            RuleFor(x => x.JudgedTraceFeedbackId).NotEmpty();
            RuleFor(x => x.TraceId).NotEmpty();
            RuleFor(x => x.JudgeRunId).NotEmpty();
            RuleFor(x => x.ReasoningFeedbackText).Must(text => !string.IsNullOrWhiteSpace(text))
                .WithMessage("Reasoning feedback text is required.");
        }
    }
}
