using Judge.Data;
using Judge.Data.Models;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Projects.Contracts.Features.GetAllProjectVersions;
using Serilog;
using Shared;
using System;
using System.Collections.Generic;
using System.Text;

namespace Judge.Features.GetAllJudgeCollectionsByVersion
{
    public class GetAllJudgeCollectionsByVersionHandler : IRequestHandler<GetAllJudgeCollectionsByVersionRequest, Result<GetAllJudgeCollectionsByVersionResponse>>
    {
        private static readonly ILogger logger = Log.ForContext<GetAllJudgeCollectionsByVersionHandler>();
        private readonly JudgeDbContext _dbContext;
        private readonly IMediator _mediator;

        public GetAllJudgeCollectionsByVersionHandler(JudgeDbContext dbContext, IMediator mediator)
        {
            _dbContext = dbContext;
            _mediator = mediator;
        }

        public async ValueTask<Result<GetAllJudgeCollectionsByVersionResponse>> Handle(
            GetAllJudgeCollectionsByVersionRequest request,
            CancellationToken cancellationToken
        )
        {
            var getAllVersionRequest = new GetAllProjectVersionsQuery
            {
                ProjectId = request.ProjectId,
            };

            var getAllVersionResult = await _mediator.Send(getAllVersionRequest, cancellationToken);

            if (!getAllVersionResult.IsSuccess)
            {
                return getAllVersionResult.ErrorCode;
            }

            if (!getAllVersionResult.Value.Versions.Any(v => v.VersionId == request.VersionId))
            {
                return ErrorCode.EntityNotFound;
            }

            try
            {
                // One query: the database counts and sums the runs of every collection. Loading the runs
                // themselves would also load their results JSON, which grows with every judge run.
                var judgecollections = await _dbContext.JudgeCollections
                    .AsNoTracking()
                    .Where(c => c.ProjectVersionId == request.VersionId
                            && c.IsEvaluation == request.IsEvaluation)
                    .Select(c => new JudgeCollection
                    {
                        JudgeCollectionId = c.JudgeCollectionId,
                        Name = c.Name,
                        JudgeTemplateId = c.JudgeTemplateId,
                        RunCount = c.judgeRuns.Count,
                        TraceCount = c.judgeRuns.Sum(r => r.TotalCount),
                        SuccesCount = c.judgeRuns.Sum(r => r.TrueCount),
                        FailCount = c.judgeRuns.Sum(r => r.FalseCount),
                        VersionId = c.ProjectVersionId,
                        CreatedAt = c.CreatedAt
                    })
                    .ToListAsync(cancellationToken);

                return new GetAllJudgeCollectionsByVersionResponse
                {
                    JudgeCollections = judgecollections
                };
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Error loading judge collections for projectversion {VersionId}", request.VersionId);
                return ErrorCode.DatabaseError;
            }
        }
    }
}
