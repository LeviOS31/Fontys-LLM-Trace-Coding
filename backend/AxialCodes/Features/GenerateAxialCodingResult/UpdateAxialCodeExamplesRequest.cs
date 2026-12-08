using FluentValidation;
using Mediator;
using Shared;

namespace AxialCodes.Features.UpdateAxialCodeExamples;

public sealed record AxialCodeExampleUpdate
{
    public required string Trace { get; init; }
    public required string Reasoning { get; init; }
}

public sealed record UpdateAxialCodeExamplesRequest : IRequest<Result<UpdateAxialCodeExamplesResponse>>
{
    public required Guid ProjectId { get; init; }
    public required Guid ProjectVersionId { get; init; }
    public required Guid UserId { get; init; }
    public required Guid AxialCodeId { get; init; }

    /// <summary>Null clears the positive example.</summary>
    public AxialCodeExampleUpdate? Positive { get; init; }

    /// <summary>Null clears the negative example.</summary>
    public AxialCodeExampleUpdate? Negative { get; init; }
}

public sealed record UpdateAxialCodeExamplesResponse;

public sealed class UpdateAxialCodeExamplesRequestValidator : AbstractValidator<UpdateAxialCodeExamplesRequest>
{
    public UpdateAxialCodeExamplesRequestValidator()
    {
        RuleFor(x => x.ProjectId).NotEmpty();
        RuleFor(x => x.ProjectVersionId).NotEmpty();
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.AxialCodeId).NotEmpty();
    }
}