using AxialCodes.Features.GenerateAxialCodingResult;
using Shared.Models;

namespace AxialCodes.Features.GenerateAxialCodeForAssessment
{
    public record GenerateAxialCodeForAssessmentResponse
    {
        public required Guid AxialCodeId { get; init; }
        public IEnumerable<AxialCodeViewModel>? AxialCodes { get; init; }
        public required OutputSafetyReview SafetyReview { get; init; }
    }
}
