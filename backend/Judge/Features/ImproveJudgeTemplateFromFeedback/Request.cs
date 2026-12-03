using FluentValidation;
using Mediator;
using Shared;

namespace Judge.Features.ImproveJudgeTemplateFromFeedback;

public sealed record ImproveJudgeTemplateFromFeedbackRequest
    : IRequest<Result<ImproveJudgeTemplateFromFeedbackResponse>>
{
    public required Guid UserId { get; init; }
    public required Guid ProjectId { get; init; }
    public required Guid ProjectVersionId { get; init; }
    public required Guid JudgeCollectionId { get; init; }
    public required Guid JudgeRunId { get; init; }
    public required Guid JudgeTemplateId { get; init; }
}

public sealed class ImproveJudgeTemplateFromFeedbackRequestValidator
    : AbstractValidator<ImproveJudgeTemplateFromFeedbackRequest>
{
    public ImproveJudgeTemplateFromFeedbackRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.ProjectId).NotEmpty();
        RuleFor(x => x.ProjectVersionId).NotEmpty();
        RuleFor(x => x.JudgeCollectionId).NotEmpty();
        RuleFor(x => x.JudgeRunId).NotEmpty();
        RuleFor(x => x.JudgeTemplateId).NotEmpty();
    }
}

public sealed record ImproveJudgeTemplateFromFeedbackResponse
{
    public required string GuidelineSummary { get; init; }
    public required string OriginalTemplateContent { get; init; }
    public required string ProposedTemplateContent { get; init; }
}
