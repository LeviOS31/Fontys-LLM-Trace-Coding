using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Shouldly;
using Traces.Data;
using Traces.Data.Models;

namespace Traces.Tests.Data;

public class LookupIndexTests
{
    private static TracesDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<TracesDbContext>().UseNpgsql("Host=localhost;Database=unused").Options);

    [Fact]
    public void Model_HasTraceCollectionProjectVersionIdIndex()
    {
        using var context = CreateContext();

        var indexes = context.Model.FindEntityType(typeof(TraceCollection))!.GetIndexes();

        indexes.ShouldContain(index => index.Properties.Count == 1 && index.Properties[0].Name == "ProjectVersionId");
    }

    [Fact]
    public void AddLookupIndexesMigration_CreatesTraceCollectionProjectVersionIdIndex()
    {
        using var context = CreateContext();
        var migrations = context.GetService<IMigrationsAssembly>();

        var migrationType = migrations.Migrations.Single(m => m.Key.EndsWith("_AddLookupIndexes")).Value;
        var migration = migrations.CreateMigration(migrationType, context.Database.ProviderName!);

        migration
            .UpOperations.OfType<CreateIndexOperation>()
            .ShouldContain(op => op.Table == "TraceCollections" && op.Columns.SequenceEqual(new[] { "ProjectVersionId" }));
    }
}
