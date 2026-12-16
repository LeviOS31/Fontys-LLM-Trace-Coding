using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Shouldly;
using JudgeTemplates.Data;
using JudgeTemplates.Data.Models;

namespace JudgeTemplates.Tests.Data;

public class LookupIndexTests
{
    private static JudgeTemplatesDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<JudgeTemplatesDbContext>().UseNpgsql("Host=localhost;Database=unused").Options);

    [Fact]
    public void Model_HasJudgeTemplateProjectVersionIdIndex()
    {
        using var context = CreateContext();

        var indexes = context.Model.FindEntityType(typeof(JudgeTemplate))!.GetIndexes();

        indexes.ShouldContain(index => index.Properties.Count == 1 && index.Properties[0].Name == "ProjectVersionId");
    }

    [Fact]
    public void AddLookupIndexesMigration_CreatesJudgeTemplateProjectVersionIdIndex()
    {
        using var context = CreateContext();
        var migrations = context.GetService<IMigrationsAssembly>();

        var migrationType = migrations.Migrations.Single(m => m.Key.EndsWith("_AddLookupIndexes")).Value;
        var migration = migrations.CreateMigration(migrationType, context.Database.ProviderName!);

        migration
            .UpOperations.OfType<CreateIndexOperation>()
            .ShouldContain(op => op.Table == "JudgeTemplates" && op.Columns.SequenceEqual(new[] { "ProjectVersionId" }));
    }
}
