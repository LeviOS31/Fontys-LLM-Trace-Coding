using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Settings.Data;

namespace Settings.Tests.Data;

public class SettingsDbContextMigrationsTests
{
    [Fact]
    public void Model_HasNoPendingChangesComparedToMigrations()
    {
        // Arrange — the seeded LLM settings come from configuration; these are the MigrationRunner's values
        // (backend/MigrationRunner/appsettings.json). No connection is opened.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["AI:Provider"] = "ollama",
                    ["AI:ollama:Endpoint"] = "http://localhost:11434/",
                    ["AI:ollama:Model"] = "qwen3.5:35b-a3b",
                }
            )
            .Build();
        var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).BuildServiceProvider();
        var options = new DbContextOptionsBuilder<SettingsDbContext>()
            .UseNpgsql("Host=localhost;Database=unused")
            .UseApplicationServiceProvider(services)
            .Options;
        using var context = new SettingsDbContext(options);

        // Act
        var hasPendingChanges = context.Database.HasPendingModelChanges();

        // Assert
        Assert.False(hasPendingChanges, "The Settings model (or its seed data) changed without a matching migration.");
    }
}
