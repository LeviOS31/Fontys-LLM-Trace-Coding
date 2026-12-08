namespace JudgeTemplates.Contracts.Features.InternalGetJudgeTemplates;

public record InternalGetJudgeTemplatesResponse
{
    public required JudgeTemplateViewModel[] JudgeTemplates { get; init; }
}

public record JudgeTemplateViewModel 
{
    public required Guid JudgeTemplateId { get; init; }
    public required string Name { get; init; }
    public required string Content { get; init; }
    public required bool IsDeprecated { get; init; }
    public required int VersionNumber { get; init; }
}