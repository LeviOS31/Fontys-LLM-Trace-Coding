using System;
using System.Collections.Generic;
using System.Text;

namespace Judge.Features.GetJudgedTraceFeedback
{
    public record GetJudgedTraceFeedbackResponse
    {
        public required Guid JudgedTraceFeedbackId { get; init; }
        public required Guid TraceId { get; init; }
        public required Guid JudgeRunId { get; init; }
        public required Guid JudgeTemplateId { get; init; }
        public required bool VerdictFeedback { get; init; }
        public required bool ReasoningFeedback { get; init; }
        public required string ReasoningFeedbackText { get; init; }

    }
}
