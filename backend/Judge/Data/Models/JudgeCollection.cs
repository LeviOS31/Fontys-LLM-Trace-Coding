using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Judge.Data.Models
{
    public class JudgeCollection
    {
        public required string Name { get; set; }
        public required DateTimeOffset CreatedAt { get; init; }
        public required Guid JudgeCollectionId { get; init; }
        public required Guid ProjectVersionId { get; init; }
        public Guid? JudgeTemplateId { get; init; }
        public ICollection<JudgeRun> judgeRuns { get; init; } = new List<JudgeRun>();
        public required bool IsEvaluation { get; init; }
    }

    internal sealed class JudgeCollectionEntityConfiguration: IEntityTypeConfiguration<JudgeCollection>
    {
        public void Configure(EntityTypeBuilder<JudgeCollection> builder)
        {
            builder.HasKey(x => x.JudgeCollectionId);
            builder.HasMany(x => x.judgeRuns).WithOne(x => x.JudgeCollection).HasForeignKey(x => x.JudgeCollectionId);
            builder
                .HasIndex(x => new { x.ProjectVersionId, x.JudgeTemplateId })
                .IsUnique()
                .HasFilter("\"IsEvaluation\" = false AND \"JudgeTemplateId\" IS NOT NULL");
        }
    }
}
