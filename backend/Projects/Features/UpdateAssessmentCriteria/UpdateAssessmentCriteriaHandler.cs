using System.Data.Common;
using Projects.Data;
using Projects.Data.Models;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Projects.Contracts.Features.GetProject;
using Serilog;
using Shared;

namespace Projects.Features.UpdateAssessmentCriterion;

public class UpdateAssessmentCriterionHandler
    : IRequestHandler<UpdateAssessmentCriterionRequest, Result<UpdateAssessmentCriterionResponse>>
{
    private static readonly ILogger Logger = Log.ForContext<UpdateAssessmentCriterionHandler>();
    private readonly ProjectDbContext _projectDbContext;
    private readonly IMediator _mediator;

    public UpdateAssessmentCriterionHandler(ProjectDbContext projectDbContext, IMediator mediator)
    {
        _projectDbContext = projectDbContext;
        _mediator = mediator;
    }

    public async ValueTask<Result<UpdateAssessmentCriterionResponse>> Handle(
        UpdateAssessmentCriterionRequest request,
        CancellationToken cancellationToken
    )
    {
        // Project ownership tested in the GetProjectQuery

        var getProjectQuery = new GetProjectQuery { ProjectId = request.ProjectId, UserId = request.UserId };
        var getProjectResult = await _mediator.Send(getProjectQuery, cancellationToken);

        if (!getProjectResult.IsSuccess)
        {
            Logger.Warning(
                "Failed to retrieve project {ProjectId} for user {UserId}. Error: {ErrorCode}",
                request.ProjectId,
                request.UserId,
                getProjectResult.ErrorCode
            );
            return getProjectResult.ErrorCode!.Value;
        }

        AssessmentCriteria? assessmentCriterion;
        try
        {
            assessmentCriterion = await _projectDbContext.AssessmentCriterias.FirstOrDefaultAsync(
                c => c.ProjectId == request.ProjectId && c.CriteriaId == request.CriterionId,
                cancellationToken
            );
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
        {
            Logger.Error(
                ex,
                "Error retrieving criterion {CriterionId} for project {ProjectId}",
                request.CriterionId,
                request.ProjectId
            );
            return ErrorCode.DatabaseError;
        }

        if (assessmentCriterion is null)
        {
            Logger.Warning(
                "Assessment criterion {CriterionId} for project {ProjectId} was not found",
                request.CriterionId,
                request.ProjectId
            );
            return ErrorCode.EntityNotFound;
        }

        assessmentCriterion.Criteria = request.Criterion;

        try
        {
            await _projectDbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
        {
            Logger.Error(
                ex,
                "Error updating criterion {CriterionId} for project {ProjectId}",
                request.CriterionId,
                request.ProjectId
            );
            return ErrorCode.DatabaseError;
        }

        return new UpdateAssessmentCriterionResponse
        {
            CriterionId = assessmentCriterion.CriteriaId,
            ProjectId = assessmentCriterion.ProjectId,
            Criterion = assessmentCriterion.Criteria,
        };
    }
}
