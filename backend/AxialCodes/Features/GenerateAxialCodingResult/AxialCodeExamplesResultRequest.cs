using Mediator;
using Shared;

namespace AxialCodes.Features.GenerateAxialCodingResult;

public sealed record FindAxialCodeExamplesRequest : IRequest<Result<FindAxialCodeExamplesResponse>>
{
    public required Guid UserId { get; init; }
    public required Guid ProjectId { get; init; }
    public required Guid ProjectVersionId { get; init; }
    public required Guid AxialCodeId { get; init; }
}

public sealed record ExampleSuggestion
{
    public required string Trace { get; init; }
    public required string Reasoning { get; init; }
}

public sealed record FindAxialCodeExamplesResponse
{
    public ExampleSuggestion? Positive { get; init; }
    public ExampleSuggestion? Negative { get; init; }
}