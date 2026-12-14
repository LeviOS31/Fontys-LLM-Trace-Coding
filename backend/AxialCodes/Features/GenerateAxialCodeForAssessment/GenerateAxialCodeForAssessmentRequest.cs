using AxialCodes.Features.GenerateAxialCodingResult;
using FluentValidation;
using Mediator;
using Shared;

namespace AxialCodes.Features.GenerateAxialCodeForAssessment
{
    public class GenerateAxialCodeForAssessmentRequest : IRequest<Result<GenerateAxialCodeForAssessmentResponse>>
    {
        public required Guid ProjectId { get; init; }
        public required Guid ProjectVersionId { get; init; }
        public required Guid UserId { get; init; }
        public required string? Feedback { get; init; }
        public required IEnumerable<AxialCodeViewModel>? AxialCodes { get; init; }
    }
}
