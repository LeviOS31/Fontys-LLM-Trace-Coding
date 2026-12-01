using System;
using System.Collections.Generic;
using System.Text;

namespace Judge.Features.EditJudgedTraceFeedback
{
    public sealed record EditJudgedTraceFeedbackResponse
    {
        public required Guid JudgedTraceId { get; init; }
        public required bool VerdictFeedback { get; init; }
        public required bool ReasoningFeedback { get; init; }
        public required string ReasoningFeedbackText { get; init; }
    }
}
