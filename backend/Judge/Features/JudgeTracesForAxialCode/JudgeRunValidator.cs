using Judge.Data.Models;
using RawLLMOutputs.Contracts.Features.GetRawLLMOutput;
using Traces.Contracts.Features.InternalGetTraceTranscripts;

namespace Judge.Features.JudgeTracesForAxialCode;

public static class JudgeRunValidator
{
    // Before any LLM call: is what we are about to judge what was asked for?
    public static List<string> CheckInputs(
        IEnumerable<Guid> requestedTemplateIds,
        IEnumerable<Guid> foundTemplateIds,
        IEnumerable<Guid> requestedRawIds,
        IEnumerable<GetRawLLMOutputResponse> rawOutputs,
        IEnumerable<TraceTranscriptViewModel> traces
    )
    {
        var problems = new List<string>();

        var missingTemplates = requestedTemplateIds.Except(foundTemplateIds).ToList();
        if (missingTemplates.Count > 0)
            problems.Add($"Judge templates not found: {string.Join(", ", missingTemplates)}");

        var missingRaw = requestedRawIds.Except(rawOutputs.Select(r => r.RawLLMOutputId)).ToList();
        if (missingRaw.Count > 0)
            problems.Add($"Raw LLM outputs not found: {string.Join(", ", missingRaw)}");

        problems.AddRange(
            traces
                .Where(t => string.IsNullOrWhiteSpace(t.Transcript))
                .Select(t => $"Trace {t.TraceId} has an empty transcript")
        );
        problems.AddRange(
            rawOutputs
                .Where(r => string.IsNullOrWhiteSpace(r.Output))
                .Select(r => $"Raw LLM output {r.RawLLMOutputId} is empty")
        );
        problems.AddRange(
            traces
                .GroupBy(t => t.TraceId)
                .Where(g => g.Count() > 1)
                .Select(g => $"Trace {g.Key} appears more than once")
        );

        return problems;
    }

    // After judging one template: is the output complete and consistent?
    public static List<string> CheckResults(
        IReadOnlyCollection<TraceJudgeResultViewModel> results,
        Guid templateId,
        IReadOnlyCollection<Guid> expectedIds
    )
    {
        var problems = new List<string>();

        if (results.Count != expectedIds.Count)
            problems.Add($"Expected {expectedIds.Count} results but got {results.Count}");

        problems.AddRange(
            results
                .Where(r => r.JudgeTemplateId != templateId)
                .Select(r => $"Result for {r.TraceId} has the wrong template id")
        );
        problems.AddRange(
            results
                .Where(r => !expectedIds.Contains(r.TraceId))
                .Select(r => $"Result refers to unknown id {r.TraceId}")
        );
        problems.AddRange(
            results
                .GroupBy(r => r.TraceId)
                .Where(g => g.Count() > 1)
                .Select(g => $"Duplicate result for {g.Key}")
        );
        problems.AddRange(
            expectedIds.Except(results.Select(r => r.TraceId)).Select(id => $"No result for {id}")
        );

        problems.AddRange(
            results
                .Where(r =>
                    r.Status == "Success"
                    && (r.Verdict is not ("True" or "False") || string.IsNullOrWhiteSpace(r.Reasoning))
                )
                .Select(r => $"Success result for {r.TraceId} has no valid verdict or reasoning")
        );
        problems.AddRange(
            results
                .Where(r => r.Status == "Error" && string.IsNullOrWhiteSpace(r.Error))
                .Select(r => $"Error result for {r.TraceId} has no error message")
        );

        // The run counts (true + false + failed) must add up to the total.
        var counted = results.Count(r =>
            (r.Status == "Success" && r.Verdict is "True" or "False") || r.Status == "Error"
        );
        if (counted != results.Count)
            problems.Add("True, false and failed counts do not add up to the total");

        return problems;
    }
}
