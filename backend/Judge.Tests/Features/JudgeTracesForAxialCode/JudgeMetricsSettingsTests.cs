using Judge.Features.JudgeTracesForAxialCode;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace Judge.Tests.Features.JudgeTracesForAxialCode;

public class JudgeMetricsSettingsTests
{
    private static JudgeMetricsSettings Read(params (string Key, string Value)[] values) =>
        JudgeMetricsSettings.FromConfiguration(
            new ConfigurationBuilder()
                .AddInMemoryCollection(values.ToDictionary(v => $"Judge:Metrics:{v.Key}", v => (string?)v.Value))
                .Build()
        );

    [Fact]
    public void Defaults_Run100TimesAndMeasureConfidenceOn20MajorityRuns()
    {
        var settings = Read();

        settings.Runs.ShouldBe(100);
        settings.ConfidenceRuns.ShouldBe(20);
        settings.ConclusionMarkers.ShouldBe(VerdictConfidence.DefaultConclusionMarkers);
        settings.TopLogprobs.ShouldBe(20);
        settings.MaxConcurrency.ShouldBe(4);
        settings.Temperature.ShouldBeNull();
        settings.MaxRateLimitRetries.ShouldBe(5);
    }

    [Fact]
    public void ReadsConfiguredValuesAndKeepsThemInRange()
    {
        var settings = Read(("Runs", "10"), ("TopLogprobs", "50"), ("MaxConcurrency", "0"), ("Temperature", "0.8"));

        settings.Runs.ShouldBe(10);
        settings.TopLogprobs.ShouldBe(20); // providers allow at most 20
        settings.MaxConcurrency.ShouldBe(1);
        settings.Temperature.ShouldBe(0.8f);
    }

    [Fact]
    public void ReadsTheConfidenceRunsAndConclusionMarkers()
    {
        var settings = Read(("ConfidenceRuns", "10"), ("ConclusionMarkers:0", "consequently"), ("ConclusionMarkers:1", "to sum up"));

        settings.ConfidenceRuns.ShouldBe(10);
        settings.ConclusionMarkers.ShouldBe(["consequently", "to sum up"]);
    }
}
