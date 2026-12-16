using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Shouldly;
using Projects.Data;
using Projects.Data.Models;

namespace Projects.Tests.Data;

public class LookupIndexTests
{
    private static ProjectDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ProjectDbContext>().UseNpgsql("Host=localhost;Database=unused").Options);

    [Fact]
    public void Model_HasProjectUserIdIndex()
    {
        using var context = CreateContext();

        var indexes = context.Model.FindEntityType(typeof(Project))!.GetIndexes();

        indexes.ShouldContain(index => index.Properties.Count == 1 && index.Properties[0].Name == "UserId");
    }

    [Fact]
    public void AddLookupIndexesMigration_CreatesProjectUserIdIndex()
    {
        using var context = CreateContext();
        var migrations = context.GetService<IMigrationsAssembly>();

        var migrationType = migrations.Migrations.Single(m => m.Key.EndsWith("_AddLookupIndexes")).Value;
        var migration = migrations.CreateMigration(migrationType, context.Database.ProviderName!);

        migration
            .UpOperations.OfType<CreateIndexOperation>()
            .ShouldContain(op => op.Table == "Projects" && op.Columns.SequenceEqual(new[] { "UserId" }));
    }
}
