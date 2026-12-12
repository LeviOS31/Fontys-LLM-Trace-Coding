using System.Text.Json;
using Judge.Data;
using Judge.Data.Models;
using Judge.Features.JudgeTracesForAxialCode;
using Judge.Features.ListJudgeRuns;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Judge.Tests.Features.ListJudgeRun;

public class ListJudgeRunsMetricsTests
{
    private static readonly Guid CollectionId = Guid.NewGuid();

    private static TraceJudgeResultViewModel Result(
        string status = "Success",
        double? consistency = null,
        double? confidence = null
    ) =>
        new()
        {
            TraceId = Guid.NewGuid(),
            JudgeTemplateId = Guid.NewGuid(),
            Status = status,
            Verdict = status == "Success" ? "True" : null,
            Confidence = confidence,
            Consistency = consistency,
        };

    private static async Task<ListJudgeRunsResponse> ListAsync(params TraceJudgeResultViewModel[] results)
    {
        var context = new JudgeDbContext(
            new DbContextOptionsBuilder<JudgeDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options
        );
        context.JudgeCollections.Add(
            new JudgeCollection
            {
                Name = "Collection",
                JudgeCollectionId = CollectionId,
                ProjectVersionId = Guid.NewGuid(),
                CreatedAt = DateTimeOffset.UtcNow,
                IsEvaluation = false,
            }
        );
        context.JudgeRuns.Add(
            new JudgeRun
            {
                JudgeRunId = Guid.NewGuid(),
                JudgeCollectionId = CollectionId,
                ResultsJson = JsonSerializer.Serialize(results),
                CreatedAt = DateTimeOffset.UtcNow,
                TotalCount = results.Length,
                TrueCount = 0,
                FalseCount = 0,
                FailedCount = 0,
            }
        );
        await context.SaveChangesAsync();

        var result = await new ListJudgeRunsHandler(context).Handle(
            new ListJudgeRunsRequest { JudgeCollectionId = CollectionId, UserId = Guid.NewGuid() },
            CancellationToken.None
        );
        return result.Value!;
    }

    [Fact]
    public async Task AveragesConfidenceOverResultsThatHaveOne()
    {
        var response = await ListAsync(Result(confidence: 0.9), Result(confidence: 0.6), Result());

        response.JudgeRuns.Single().AverageConfidence!.Value.ShouldBe(0.75, 1e-9);
    }

    [Fact]
    public async Task WhenNoResultHasMetrics_ReturnNullAverages()
    {
        var response = await ListAsync(Result(), Result());

        var run = response.JudgeRuns.Single();
        run.AverageConfidence.ShouldBeNull();
        run.AverageConsistency.ShouldBeNull();
        run.InconsistentCount.ShouldBe(0);
    }

    [Fact]
    public async Task AveragesConsistencyAndCountsInconsistentResults()
    {
        var response = await ListAsync(
            Result(consistency: 1),
            Result(consistency: 0.8),
            Result(consistency: 0.6),
            Result(status: "Error")
        );

        var run = response.JudgeRuns.Single();
        run.AverageConsistency!.Value.ShouldBe(0.8, 1e-9);
        run.InconsistentCount.ShouldBe(2);
    }

    [Fact]
    public async Task ResultsStoredWithoutMetricsOrOtherFields_DoNotBreakTheList()
    {
        // Older runs stored only some fields; the list must still load.
        var context = new JudgeDbContext(
            new DbContextOptionsBuilder<JudgeDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options
        );
        context.JudgeRuns.Add(
            new JudgeRun
            {
                JudgeRunId = Guid.NewGuid(),
                JudgeCollectionId = CollectionId,
                ResultsJson = $"[{{\"JudgeTemplateId\":\"{Guid.NewGuid()}\"}}]",
                CreatedAt = DateTimeOffset.UtcNow,
                TotalCount = 1,
                TrueCount = 0,
                FalseCount = 0,
                FailedCount = 0,
            }
        );
        await context.SaveChangesAsync();

        var result = await new ListJudgeRunsHandler(context).Handle(
            new ListJudgeRunsRequest { JudgeCollectionId = CollectionId, UserId = Guid.NewGuid() },
            CancellationToken.None
        );

        result.IsSuccess.ShouldBeTrue();
        result.Value!.JudgeRuns.Single().AverageConfidence.ShouldBeNull();
    }
}
