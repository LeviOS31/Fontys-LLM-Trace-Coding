namespace Api.Endpoints.Judge.Dtos;

public sealed record ImproveJudgeTemplateDto
{
    public required Guid JudgeTemplateId { get; init; }
}
