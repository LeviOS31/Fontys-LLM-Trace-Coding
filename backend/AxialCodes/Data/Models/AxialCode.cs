using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AxialCodes.Data.Models;

public class AxialCode
{

        // "User: ...\nAssistant: ..." with two excerpts of at most 500 chars each, plus the labels.
        public const int MaxExampleTraceLength = 1100;
        public const int MaxExampleReasoningLength = 1000;

        public required Guid AxialCodingResultId { get; init; }
        public required AxialCodingResult? AxialCodingResult { get; init; }

        public required Guid AxialCodeId { get; init; }
        public required string Label { get; init; }
        public required string Description { get; init; }
        public required ICollection<Guid> TraceIds { get; init; }

        // Whether this axial code was generated from assessment criteria, or from open codes.
        public required bool FromAssessmentCriteria { get; set; }

        // Why this axial code was created, based on its grouped open codes. Null for results generated before it existed.
        public string? Rationale { get; init; }

        // Guidelines a judge can apply to an unseen trace to decide whether it shows this behaviour,
        // derived from the grouped open codes. Null for results generated before they existed.
        public string? JudgeGuidelines { get; init; }

        // A negative trace is a candidate until user review; active results contain only approved examples.
        public string? PositiveExampleTrace { get; set; }
        public string? PositiveExampleReasoning { get; set; }
        public string? NegativeExampleTrace { get; set; }
        public string? NegativeExampleReasoning { get; set; }

    // Why each grouped open code belongs to this axial code.
    public ICollection<AxialCodeOpenCodeJustification> OpenCodeJustifications { get; init; } = [];

        public string? Feedback { get; set; }
}

internal sealed class AxialCodeEntityConfiguration : IEntityTypeConfiguration<AxialCode>
{
        public void Configure(EntityTypeBuilder<AxialCode> builder)
        {
                builder.HasKey(x => x.AxialCodeId);

                builder.Property(x => x.Label);
                builder.Property(x => x.Description);
                builder.Property(x => x.Feedback);
                builder.Property(x => x.JudgeGuidelines);
                builder.Property(x => x.PositiveExampleTrace).HasMaxLength(AxialCode.MaxExampleTraceLength);
                builder.Property(x => x.PositiveExampleReasoning).HasMaxLength(AxialCode.MaxExampleReasoningLength);
                builder.Property(x => x.NegativeExampleTrace).HasMaxLength(AxialCode.MaxExampleTraceLength);
                builder.Property(x => x.NegativeExampleReasoning).HasMaxLength(AxialCode.MaxExampleReasoningLength);

                builder.PrimitiveCollection(x => x.TraceIds);

                builder
                    .HasMany(x => x.OpenCodeJustifications)
                    .WithOne(x => x.AxialCode)
                    .HasForeignKey(x => x.AxialCodeId)
                    .OnDelete(DeleteBehavior.Cascade);
        }
}