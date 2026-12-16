using Microsoft.Extensions.Configuration;
using Shared.Llm;
using Shouldly;

namespace Shared.Tests.Llm;

public class OllamaSettingsTests
{
    private static OllamaSettings Read(params (string Key, string Value)[] values) =>
        OllamaSettings.FromConfiguration(
            new ConfigurationBuilder()
                .AddInMemoryCollection(values.ToDictionary(v => $"AI:Ollama:{v.Key}", v => (string?)v.Value))
                .Build()
        );

    [Fact]
    public void WithoutConfiguration_UsesSafeDefaultsForACpuServer()
    {
        var settings = Read();

        settings.Timeout.ShouldBe(TimeSpan.FromSeconds(600));
        settings.MaxConcurrentRequests.ShouldBe(1);
        settings.ContextLength.ShouldBeNull();
        settings.Think.ShouldBeNull();
    }

    [Fact]
    public void ReadsEveryValue()
    {
        var settings = Read(
            ("TimeoutSeconds", "120"),
            ("MaxConcurrentRequests", "2"),
            ("ContextLength", "8192"),
            ("Think", "false")
        );

        settings.Timeout.ShouldBe(TimeSpan.FromSeconds(120));
        settings.MaxConcurrentRequests.ShouldBe(2);
        settings.ContextLength.ShouldBe(8192);
        settings.Think.ShouldBe(false);
    }

    [Fact]
    public void FallsBackToTheOlderTimeoutMinutesSetting()
    {
        Read(("TimeoutMinutes", "10")).Timeout.ShouldBe(TimeSpan.FromMinutes(10));
        Read(("TimeoutMinutes", "10"), ("TimeoutSeconds", "60")).Timeout.ShouldBe(TimeSpan.FromSeconds(60));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    public void AllowsAtLeastOneRequest(string maxConcurrentRequests)
    {
        Read(("MaxConcurrentRequests", maxConcurrentRequests)).MaxConcurrentRequests.ShouldBe(1);
    }

    [Fact]
    public void AZeroContextLengthKeepsTheServerDefault()
    {
        Read(("ContextLength", "0")).ContextLength.ShouldBeNull();
    }
}
