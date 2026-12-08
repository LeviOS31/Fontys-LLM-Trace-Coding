using Judge.Features.GetJudgedTraceFeedback;
using System;
using System.Collections.Generic;
using System.Text;

namespace Judge.Features.GetJudgedTraceFeedbacksforRun
{
    public record GetJudgedTraceFeedbacksforRunResponse
    {
        public required IEnumerable<GetJudgedTraceFeedbackResponse> JudgedTraceFeedbacks { get; init; }
    }
}
