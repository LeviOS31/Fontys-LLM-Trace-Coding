using FluentValidation;
using System;
using System.Collections.Generic;
using System.Text;

namespace Judge.Features.SetJudgedTraceFeedback
{
    public class SetJudgedTraceFeedbackRequest
    {
        public required Guid JudgeRunId { get; init; }
        public required Guid JudgeTemplateId { get; init; }
        public required Guid TraceId { get; init; }
        public required bool VerdictFeedback { get; init; }
        public required bool ReasoningFeedback { get; init; }
        public string ReasoningFeedbackText { get; init; }
    }

    public sealed class SetJudgedTraceFeedbackRequestValidator : AbstractValidator<SetJudgedTraceFeedbackRequest>
    {
        public SetJudgedTraceFeedbackRequestValidator()
        {
            RuleFor(x => x.JudgeRunId).NotEmpty();
            RuleFor(x => x.JudgeTemplateId).NotEmpty();
            RuleFor(x => x.TraceId).NotEmpty();
            RuleFor(x => x.VerdictFeedback).NotEmpty();
            RuleFor(x => x.ReasoningFeedback).NotEmpty();
            RuleFor(x => x.ReasoningFeedbackText).NotEmpty();
        }
    }
}
