namespace Api.Endpoints.Judge.Dtos
{
    public class JudgeBodyDto
    {
        public required List<Guid> JudgeTemplateIds { get; set; }
        public Guid[]? TraceCollectionIds { get; init; }
        public bool IsEvaluation { get; init; } = true;
        public Guid[]? RawLLMOutputIds { get; init; }
        public bool CheckConsistency { get; init; }
    }
}
