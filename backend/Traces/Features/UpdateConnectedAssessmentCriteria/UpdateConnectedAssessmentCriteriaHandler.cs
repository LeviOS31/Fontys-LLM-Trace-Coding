using Mediator;
using Microsoft.EntityFrameworkCore;
using Projects.Contracts.Features.GetAllAssessmentCriteriaOfProject;
using Serilog;
using Shared;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Text;
using Traces.Data;
using Traces.Data.Models;

namespace Traces.Features.UpdateConnectedAssessmentCriteria
{
    public class UpdateConnectedAssessmentCriteriaHandler
    : IRequestHandler<UpdateConnectedAssessmentCriteriaRequest, Result<UpdateConnectedAssessmentCriteriaResponse>>
    {
        private static readonly ILogger logger = Log.ForContext<UpdateConnectedAssessmentCriteriaHandler>();

        private readonly TracesDbContext _tracesDbContext;
        private readonly IMediator _mediator;

        public UpdateConnectedAssessmentCriteriaHandler(TracesDbContext tracesDbContext, IMediator mediator)
        {
            _tracesDbContext = tracesDbContext;
            _mediator = mediator;
        }

        public async ValueTask<Result<UpdateConnectedAssessmentCriteriaResponse>> Handle(
            UpdateConnectedAssessmentCriteriaRequest request,
            CancellationToken cancellationToken
        )
        {
            var assessmentcriteriaResult = await _mediator.Send(
                new GetAllAssessmentCriteriaOfProjectQuery()
                {
                    ProjectId = request.ProjectId,
                },
                cancellationToken
            );

            if (!assessmentcriteriaResult.IsSuccess)
            {
                logger.Warning(
                    "Failed to retrieve assessment criteria for project {ProjectId}. Error: {ErrorCode}",
                    request.ProjectId,
                    assessmentcriteriaResult.ErrorCode
                );
                return assessmentcriteriaResult.ErrorCode;
            }

            foreach (var criterionId in request.ConnectedAssessmentCriteria)
            {
                if (!assessmentcriteriaResult.Value.criteriaList.Exists(ac => ac.CriterionId == criterionId))
                {
                    logger.Warning(
                        "Assessment criteria {AssessmentCriteriaId} does not exist for project {ProjectId}.",
                        criterionId,
                        request.ProjectId
                    );
                    return ErrorCode.EntityNotFound;
                }
            }

            Trace? trace;
            try
            {
                trace = await _tracesDbContext
                    .Traces.Include(t => t.TraceCollection)
                    .FirstOrDefaultAsync(
                        t => t.TraceId == request.TraceId && t.TraceCollection.ProjectVersionId == request.VersionId,
                        cancellationToken
                    );
            }
            catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
            {
                logger.Error(ex, "Failed to fetch trace with TraceId: {TraceId}", request.TraceId);
                return ErrorCode.DatabaseError;
            }


            if (trace is null)
            {
                logger.Error("Trace with  TraceId: {TraceId} returned not found", request.TraceId);
                return ErrorCode.EntityNotFound;
            }

            int changes;

            var connectedAssessmentCriteria = new List<Guid>();
            foreach (var criterionId in request.ConnectedAssessmentCriteria)
            {
                    connectedAssessmentCriteria.Add(criterionId);
            }

            trace.ConnectedAssessmentCriteria = connectedAssessmentCriteria;
            trace.UpdatedAt = DateTime.UtcNow;

            try
            {
                await _tracesDbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
            {
                logger.Error(ex, "Failed to update connected assessment criteria of trace with ID {TraceId}", request.TraceId);
                return ErrorCode.DatabaseError;
            }

            return new UpdateConnectedAssessmentCriteriaResponse();
        }
    }
}
