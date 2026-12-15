using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Judge.Data.Models;

public class UploadedTraceReview
{
    public required Guid UploadedTraceReviewId { get; init; }
    public required Guid ProjectVersionId { get; init; }
    public required Guid TraceCollectionId { get; init; }
    public required Guid TraceId { get; init; }
    public required bool IsAcceptable { get; set; }
    public required string Notes { get; set; }
    public required DateTimeOffset ReviewedAt { get; set; }
}

internal sealed class UploadedTraceReviewEntityConfiguration : IEntityTypeConfiguration<UploadedTraceReview>
{
    public void Configure(EntityTypeBuilder<UploadedTraceReview> builder)
    {
        builder.HasKey(review => review.UploadedTraceReviewId);
        builder.HasIndex(review => new { review.TraceCollectionId, review.TraceId }).IsUnique();
    }
}
