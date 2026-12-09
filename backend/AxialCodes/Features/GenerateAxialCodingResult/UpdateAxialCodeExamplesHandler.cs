using System.Data.Common;
using AxialCodes.Data;
using AxialCodes.Data.Models;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Projects.Contracts.Features.GetProject;
using Serilog;
using Shared;

namespace AxialCodes.Features.UpdateAxialCodeExamples;

public class UpdateAxialCodeExamplesHandler
    : IRequestHandler<UpdateAxialCodeExamplesRequest, Result<UpdateAxialCodeExamplesResponse>>
{
    private static readonly ILogger Logger = Log.ForContext<UpdateAxialCodeExamplesHandler>();
    private readonly IMediator _mediator;
    private readonly AxialCodeDbContext _dbContext;

    public UpdateAxialCodeExamplesHandler(IMediator mediator, AxialCodeDbContext dbContext)
    {
        _mediator = mediator;
        _dbContext = dbContext;
    }

    public async ValueTask<Result<UpdateAxialCodeExamplesResponse>> Handle(
        UpdateAxialCodeExamplesRequest request,
        CancellationToken cancellationToken
    )
    {
        // Permission validation
        var getProjectResult = await _mediator.Send(
            new GetProjectQuery { UserId = request.UserId, ProjectId = request.ProjectId },
            cancellationToken
        );
        if (getProjectResult.IsError)
        {
            return getProjectResult.ErrorCode!;
        }

        // Is the version part of the project?
        if (getProjectResult.Value.Versions.Find(v => v.VersionId == request.ProjectVersionId) == null)
        {
            return ErrorCode.InvalidRequest;
        }

        if (!IsValid(request.Positive) || !IsValid(request.Negative))
        {
            return ErrorCode.InvalidRequest;
        }

        try
        {
            // Works for the active result and for a draft that was not approved yet.
            var axialCode = await _dbContext
                .AxialCodingResults.Where(r => r.ProjectVersionId == request.ProjectVersionId)
                .SelectMany(r => r.AxialCodes)
                .FirstOrDefaultAsync(c => c.AxialCodeId == request.AxialCodeId, cancellationToken);

            if (axialCode is null)
            {
                return ErrorCode.EntityNotFound;
            }

            axialCode.PositiveExampleTrace = request.Positive?.Trace.Trim();
            axialCode.PositiveExampleReasoning = request.Positive?.Reasoning.Trim();
            axialCode.NegativeExampleTrace = request.Negative?.Trace.Trim();
            axialCode.NegativeExampleReasoning = request.Negative?.Reasoning.Trim();

            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
        {
            Logger.Error(
                ex,
                "Error updating examples of axial code {AxialCodeId} in project version {ProjectVersionId}",
                request.AxialCodeId,
                request.ProjectVersionId
            );
            return ErrorCode.DatabaseError;
        }

        return new UpdateAxialCodeExamplesResponse();
    }

    private static bool IsValid(AxialCodeExampleUpdate? example) =>
        example is null
        || (
            !string.IsNullOrWhiteSpace(example.Trace)
            && example.Trace.Length <= AxialCode.MaxExampleTraceLength
            && !string.IsNullOrWhiteSpace(example.Reasoning)
            && example.Reasoning.Length <= AxialCode.MaxExampleReasoningLength
        );
}