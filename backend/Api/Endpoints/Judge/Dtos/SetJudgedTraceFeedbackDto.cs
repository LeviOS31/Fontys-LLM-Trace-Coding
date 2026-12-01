namespace Api.Endpoints.Judge.Dtos
{
    public class SetJudgedTraceFeedbackDto
    {
        public required bool VerdictFeedback { get; init; }
        public required bool ReasoningFeedback { get; init; }
        public required string ReasoningFeedbackText { get; init; }
        public required Guid JudgeTemplateId { get; init; }
        public required Guid TraceId { get; init; }

    }
}
