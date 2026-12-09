using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System;
using System.Collections.Generic;
using System.Text;

namespace Judge.Data.Models
{
    public class JudgedTraceFeedback
    {
        public required Guid FeedbackId { get; init; }
        public required Guid JudgeRunId { get; init; }
        public required JudgeRun judgeRun { get; init; }
        public required Guid JudgeTemplateId { get; init; }
        public required Guid TraceId { get; init; }
        public required bool VerdictFeedback { get; set; }
        public required bool ReasoningFeedback { get; set; }
        public required string ReasoningFeedbackText { get; set; }
    }

    internal sealed class JudgedTraceFeedbackEntityConfiguration: IEntityTypeConfiguration<JudgedTraceFeedback>
    {
        public void Configure(EntityTypeBuilder<JudgedTraceFeedback> builder)
        {
            builder.HasKey(x => x.FeedbackId);
            builder.HasOne(x => x.judgeRun).WithMany(x => x.judgedTraceFeedbacks).HasForeignKey(x => x.JudgeRunId).IsRequired();

        }
    }
}
