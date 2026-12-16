using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Shared.Interfaces;

namespace Projects.Data.Models;

public class Project : IUserOwned
{
    public const int MinNameLength = 3;

    public required Guid ProjectId { get; set; }
    public required Guid UserId { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public bool OutputSafetyReviewEnabled { get; set; }
    public ICollection<AssessmentCriteria> AssessmentCriteria { get; set; }
    public ICollection<ProjectVersion> versions { get; set; }
}

internal sealed class ProjectEntityConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.HasKey(x => x.ProjectId);
        // Every project list is filtered by the user.
        builder.HasIndex(x => x.UserId);
        builder.Property(x => x.Name);
        builder.Property(x => x.Description);
        builder.Property(x => x.OutputSafetyReviewEnabled).HasDefaultValue(false);
        builder.HasMany(x => x.AssessmentCriteria).WithOne(x=>x.project).HasForeignKey(x => x.ProjectId).IsRequired();
        builder.HasMany(x => x.versions).WithOne(x => x.project).HasForeignKey(x => x.ProjectId).IsRequired();
    }
}
