using FluentValidation;
using Mediator;
using Shared;

namespace Judge.Features.JudgeTracesForAxialCode;

public record JudgeTracesForAxialCodeRequest : IRequest<Result<JudgeTracesForAxialCodeResponse>>
{
    public required Guid ProjectId { get; init; }
    public required Guid ProjectVersionId { get; init; }
    public List<Guid>? JudgeTemplateIds{ get; init; }
    public required Guid UserId { get; init; }
    public Guid? TraceCollectionId { get; init; }
    public Guid[]? TraceCollectionIds { get; init; }
    public Guid[]? RawLLMOutputIds { get; init; }
    public Guid? TraceId { get; init; }
    public bool IsEvaluation { get; init; } = true;

    /// <summary>Judge every item <see cref="JudgeConsistency.Repetitions"/> times to measure consistency (testing only).</summary>
    public bool CheckConsistency { get; init; }
}

public sealed class JudgeTracesForAxialCodeRequestValidator : AbstractValidator<JudgeTracesForAxialCodeRequest>
{
    public JudgeTracesForAxialCodeRequestValidator()
    {
        RuleFor(x => x.ProjectId).NotEmpty();
        RuleFor(x => x.ProjectVersionId).NotEmpty();
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.CheckConsistency)
            .Equal(false)
            .When(x => x.IsEvaluation)
            .WithMessage("Consistency can only be checked when testing judge templates.");
    }
}