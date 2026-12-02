using System.Text.Json;
using Judge.Data;
using Judge.Data.Models;
using Judge.Features.JudgeTracesForAxialCode;
using Judge.Features.ListJudgeRuns;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Judge.Tests.Features.ListJudgeRun;

public class ListJudgeRunsConfidenceTests
{
    private static readonly Guid CollectionId = Guid.NewGuid();

    private static TraceJudgeResultViewModel Result(
        double? confidence,
        string status = "Success",
        double? consistency = null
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
        var response = await ListAsync(Result(0.9), Result(0.5), Result(null), Result(null, status: "Error"));

        var run = response.JudgeRuns.Single();
        run.AverageConfidence!.Value.ShouldBe(0.7, 1e-9);
        run.LowConfidenceCount.ShouldBe(1);
    }

    [Fact]
    public async Task WhenNoResultHasConfidence_ReturnNullAverage()
    {
        var response = await ListAsync(Result(null), Result(null));

        var run = response.JudgeRuns.Single();
        run.AverageConfidence.ShouldBeNull();
        run.LowConfidenceCount.ShouldBe(0);
        run.AverageConsistency.ShouldBeNull();
        run.InconsistentCount.ShouldBe(0);
    }

    [Fact]
    public async Task AveragesConsistencyAndCountsInconsistentResults()
    {
        var response = await ListAsync(
            Result(null, consistency: 100),
            Result(null, consistency: 80),
            Result(null, consistency: 60),
            Result(null, status: "Error")
        );

        var run = response.JudgeRuns.Single();
        run.AverageConsistency!.Value.ShouldBe(80, 1e-9);
        run.InconsistentCount.ShouldBe(2);
    }
}
