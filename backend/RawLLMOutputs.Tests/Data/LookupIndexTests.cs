using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Shouldly;
using RawLLMOutputs.Data;
using RawLLMOutputs.Data.Models;

namespace RawLLMOutputs.Tests.Data;

public class LookupIndexTests
{
    private static RawLLMOutputDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<RawLLMOutputDbContext>().UseNpgsql("Host=localhost;Database=unused").Options);

    [Fact]
    public void Model_HasRawLLMOutputVersionIdIndex()
    {
        using var context = CreateContext();

        var indexes = context.Model.FindEntityType(typeof(RawLLMOutput))!.GetIndexes();

        indexes.ShouldContain(index => index.Properties.Count == 1 && index.Properties[0].Name == "VersionId");
    }

    [Fact]
    public void AddLookupIndexesMigration_CreatesRawLLMOutputVersionIdIndex()
    {
        using var context = CreateContext();
        var migrations = context.GetService<IMigrationsAssembly>();

        var migrationType = migrations.Migrations.Single(m => m.Key.EndsWith("_AddLookupIndexes")).Value;
        var migration = migrations.CreateMigration(migrationType, context.Database.ProviderName!);

        migration
            .UpOperations.OfType<CreateIndexOperation>()
            .ShouldContain(op => op.Table == "RawLLMOutputs" && op.Columns.SequenceEqual(new[] { "VersionId" }));
    }
}
