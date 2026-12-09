using System.Text.Json;
using Judge.Data;
using Judge.Features.JudgeTracesForAxialCode;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Shared;

namespace Judge.Features.ListJudgeRuns;

public class ListJudgeRunsHandler : IRequestHandler<ListJudgeRunsRequest, Result<ListJudgeRunsResponse>>
{
    private static readonly ILogger Logger = Log.ForContext<ListJudgeRunsHandler>();

    private readonly JudgeDbContext _dbContext;

    public ListJudgeRunsHandler(JudgeDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async ValueTask<Result<ListJudgeRunsResponse>> Handle(
        ListJudgeRunsRequest request,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var query = _dbContext
                .JudgeRuns.AsNoTracking()
                .Where(r => r.JudgeCollectionId == request.JudgeCollectionId);

            var totals = await query
                .GroupBy(_ => 1)
                .Select(g => new JudgeRunTotalsViewModel
                {
                    Runs = g.Count(),
                    TotalCount = g.Sum(r => r.TotalCount),
                    TrueCount = g.Sum(r => r.TrueCount),
                    FalseCount = g.Sum(r => r.FalseCount),
                    FailedCount = g.Sum(r => r.FailedCount),
                })
                .FirstOrDefaultAsync(cancellationToken);

            var runData = await query
                .OrderByDescending(r => r.CreatedAt)
                .ThenByDescending(r => r.JudgeRunId)
                .Skip(request.Offset)
                .Take(request.Limit)
                .Select(r => new
                {
                    JudgeRunId = r.JudgeRunId,
                    r.ResultsJson,
                    CreatedAt = r.CreatedAt,
                    TotalCount = r.TotalCount,
                    TrueCount = r.TrueCount,
                    FalseCount = r.FalseCount,
                    FailedCount = r.FailedCount,
                    TemplateVersionNumber = r.TemplateVersionNumber,
                })
                .ToListAsync(cancellationToken);

            var runs = runData
                .Select(r =>
                {
                    var confidences = GetNumbers(r.ResultsJson, nameof(TraceJudgeResultViewModel.Confidence));
                    var consistencies = GetNumbers(r.ResultsJson, nameof(TraceJudgeResultViewModel.Consistency));
                    return new JudgeRunSummaryViewModel
                    {
                        JudgeRunId = r.JudgeRunId,
                        JudgeTemplateId = GetJudgeTemplateId(r.ResultsJson),
                        CreatedAt = r.CreatedAt,
                        TotalCount = r.TotalCount,
                        TrueCount = r.TrueCount,
                        FalseCount = r.FalseCount,
                        FailedCount = r.FailedCount,
                        TemplateVersionNumber = r.TemplateVersionNumber,
                        AverageConfidence = confidences.Count == 0 ? null : confidences.Average(),
                        AverageConsistency = consistencies.Count == 0 ? null : consistencies.Average(),
                        InconsistentCount = consistencies.Count(c => c < 1),
                    };
                })
                .ToList();

            return new ListJudgeRunsResponse
            {
                JudgeRuns = runs,
                Totals = totals ?? new JudgeRunTotalsViewModel
                {
                    Runs = 0,
                    TotalCount = 0,
                    TrueCount = 0,
                    FalseCount = 0,
                    FailedCount = 0,
                },
            };
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error listing judge runs for collection {JudgeCollectionId}", request.JudgeCollectionId);
            return ErrorCode.DatabaseError;
        }
    }

    // Reads one numeric metric from every stored result that has it. Only that property is read, so results
    // stored by older versions (without the metric, or without other fields) never break the run list.
    private static List<double> GetNumbers(string resultsJson, string propertyName)
    {
        using var document = JsonDocument.Parse(resultsJson);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var numbers = new List<double>();
        foreach (var result in document.RootElement.EnumerateArray())
        {
            if (result.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            foreach (var property in result.EnumerateObject())
            {
                if (
                    property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase)
                    && property.Value.ValueKind == JsonValueKind.Number
                )
                {
                    numbers.Add(property.Value.GetDouble());
                }
            }
        }

        return numbers;
    }

    private static Guid? GetJudgeTemplateId(string resultsJson)
    {
        using var document = JsonDocument.Parse(resultsJson);
        var results = document.RootElement;
        if (results.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Judge run results must be an array.");
        }

        if (results.GetArrayLength() == 0)
        {
            return null;
        }

        // Every trace in a run uses the same template, so the first result identifies it.
        var firstResult = results[0];
        if (
            !firstResult.TryGetProperty(nameof(TraceJudgeResultViewModel.JudgeTemplateId), out var id)
            && !firstResult.TryGetProperty("judgeTemplateId", out id)
        )
        {
            throw new JsonException("Judge run results do not contain a judge template ID.");
        }

        return id.GetGuid();
    }
}