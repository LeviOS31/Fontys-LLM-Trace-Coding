using System;
using System.Collections.Generic;
using System.Text;

namespace Judge.Features.SetJudgedTraceFeedback
{
    public record SetJudgedTraceFeedbackResponse
    {
        public required Guid JudgedTraceFeedbackId { get; init; }

    }
}
