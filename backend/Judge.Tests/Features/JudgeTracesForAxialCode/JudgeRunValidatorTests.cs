using Judge.Features.JudgeTracesForAxialCode;
using RawLLMOutputs.Contracts.Features.GetRawLLMOutput;
using Traces.Contracts.Features.InternalGetTraceTranscripts;
using Xunit;

namespace Judge.Tests.Features.JudgeTracesForAxialCode;

public class JudgeRunValidatorTests
{
    private static readonly Guid TemplateId = Guid.NewGuid();
    private static readonly Guid TraceA = Guid.NewGuid();
    private static readonly Guid TraceB = Guid.NewGuid();

    private static TraceJudgeResultViewModel Ok(Guid traceId, Guid? templateId = null) =>
        new()
        {
            TraceId = traceId,
            JudgeTemplateId = templateId ?? TemplateId,
            Status = "Success",
            Verdict = "True",
            Reasoning = "because",
            Error = null,
            JudgingTrace = true,
        };

    [Fact]
    public void CheckResults_ReturnsNoProblems_ForACompleteRun()
    {
        var problems = JudgeRunValidator.CheckResults([Ok(TraceA), Ok(TraceB)], TemplateId, [TraceA, TraceB]);
        Assert.Empty(problems);
    }

    [Fact]
    public void CheckResults_ReportsAMissingResult()
    {
        var problems = JudgeRunValidator.CheckResults([Ok(TraceA)], TemplateId, [TraceA, TraceB]);
        Assert.Contains(problems, p => p.Contains($"No result for {TraceB}"));
    }

    [Fact]
    public void CheckResults_ReportsADuplicateResult()
    {
        var problems = JudgeRunValidator.CheckResults([Ok(TraceA), Ok(TraceA)], TemplateId, [TraceA, TraceB]);
        Assert.Contains(problems, p => p.Contains($"Duplicate result for {TraceA}"));
    }

    [Fact]
    public void CheckResults_ReportsAnUnknownTraceId()
    {
        var stranger = Guid.NewGuid();
        var problems = JudgeRunValidator.CheckResults([Ok(TraceA), Ok(stranger)], TemplateId, [TraceA]);
        Assert.Contains(problems, p => p.Contains($"unknown id {stranger}"));
    }

    [Fact]
    public void CheckResults_ReportsTheWrongTemplateId()
    {
        var problems = JudgeRunValidator.CheckResults([Ok(TraceA, Guid.NewGuid())], TemplateId, [TraceA]);
        Assert.Contains(problems, p => p.Contains("wrong template id"));
    }

    [Fact]
    public void CheckResults_ReportsASuccessWithoutReasoning()
    {
        var result = Ok(TraceA) with { Reasoning = " " };
        var problems = JudgeRunValidator.CheckResults([result], TemplateId, [TraceA]);
        Assert.Contains(problems, p => p.Contains("no valid verdict or reasoning"));
    }

    [Fact]
    public void CheckResults_ReportsASuccessWithAnInvalidVerdict()
    {
        var result = Ok(TraceA) with { Verdict = "Maybe" };
        var problems = JudgeRunValidator.CheckResults([result], TemplateId, [TraceA]);
        Assert.Contains(problems, p => p.Contains("no valid verdict or reasoning"));
    }

    [Fact]
    public void CheckResults_ReportsAnErrorWithoutMessage()
    {
        var result = Ok(TraceA) with { Status = "Error", Verdict = null, Reasoning = null, Error = null };
        var problems = JudgeRunValidator.CheckResults([result], TemplateId, [TraceA]);
        Assert.Contains(problems, p => p.Contains("no error message"));
    }

    [Fact]
    public void CheckInputs_ReportsAMissingTemplate()
    {
        var missing = Guid.NewGuid();
        var problems = JudgeRunValidator.CheckInputs(
            [TemplateId, missing],
            [TemplateId],
            [],
            Array.Empty<GetRawLLMOutputResponse>(),
            Array.Empty<TraceTranscriptViewModel>()
        );
        Assert.Contains(problems, p => p.Contains(missing.ToString()));
    }

    [Fact]
    public void CheckInputs_ReturnsNoProblems_WhenEverythingWasFound()
    {
        var problems = JudgeRunValidator.CheckInputs(
            [TemplateId],
            [TemplateId],
            [],
            Array.Empty<GetRawLLMOutputResponse>(),
            Array.Empty<TraceTranscriptViewModel>()
        );
        Assert.Empty(problems);
    }
}