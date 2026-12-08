namespace Api.Endpoints.Judge.Dtos
{
    public class EditJudgedTraceFeedbackDto
    {
        public required bool VerdictFeedback { get; init; }
        public required bool ReasoningFeedback { get; init; }
        public required string ReasoningFeedbackText { get; init; }
    }
}
