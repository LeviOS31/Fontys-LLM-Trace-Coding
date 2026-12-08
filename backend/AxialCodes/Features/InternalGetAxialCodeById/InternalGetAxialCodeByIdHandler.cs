using System.Data.Common;
using AxialCodes.Contracts.Features.GetAxialCodes;
using AxialCodes.Contracts.Features.InternalGetAxialCodeById;
using AxialCodes.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Projects.Contracts.Features.GetProject;
using Serilog;
using Shared;

namespace AxialCodes.Features.InternalGetAxialCodeById;

public class InternalGetAxialCodeByIdHandler
    : IRequestHandler<InternalGetAxialCodeByIdRequest, Result<InternalGetAxialCodeByIdResponse>>
{
    private static readonly ILogger Logger = Log.ForContext<InternalGetAxialCodeByIdHandler>();
    private readonly AxialCodeDbContext _dbContext;
    private readonly IMediator _mediator;

    public InternalGetAxialCodeByIdHandler(AxialCodeDbContext dbContext, IMediator mediator)
    {
        _dbContext = dbContext;
        _mediator = mediator;
    }

    public async ValueTask<Result<InternalGetAxialCodeByIdResponse>> Handle(
        InternalGetAxialCodeByIdRequest request,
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
        var doesProjectContainVersion =
            getProjectResult.Value.Versions.Find(v => v.VersionId == request.ProjectVersionId) != null;
        if (!doesProjectContainVersion)
        {
            return ErrorCode.InvalidRequest;
        }

        // The current-code endpoint returns the newest result, which may still be a draft.
        InternalGetAxialCodeByIdResponse? axialCode;
        try
        {
            var currentResult = await _dbContext
                .AxialCodingResults.AsNoTracking()
                .Where(result => result.ProjectVersionId == request.ProjectVersionId)
                .OrderByDescending(result => result.CreatedAt)
                .ThenByDescending(result => result.AxialCodingResultId)
                .Include(result => result.AxialCodes)
                    .ThenInclude(code => code.OpenCodeJustifications)
                .FirstOrDefaultAsync(cancellationToken);

            axialCode = currentResult?.AxialCodes
                .Where(code => code.AxialCodeId == request.AxialCodeId)
                .Select(code => new InternalGetAxialCodeByIdResponse
                {
                    AxialCodeId = code.AxialCodeId,
                    ProjectVersionId = request.ProjectVersionId,
                    Label = code.Label,
                    Description = code.Description,
                    TraceIds = code.TraceIds,
                    JudgeGuidelines = code.JudgeGuidelines,
                    OpenCodeJustifications = code.OpenCodeJustifications.Select(j =>
                        new OpenCodeJustificationViewModel
                        {
                            TraceId = j.TraceId,
                            Quote = j.Quote,
                            Justification = j.Justification,
                        }
                    ).ToList(),
                })
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
        {
            Logger.Error(ex, "Error retrieving axial code by id: {AxialCodeId}", request.AxialCodeId);
            return ErrorCode.DatabaseError;
        }

        if (axialCode is null)
        {
            return ErrorCode.EntityNotFound;
        }

        return axialCode;
    }
}
