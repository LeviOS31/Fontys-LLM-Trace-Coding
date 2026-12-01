using Judge.Data;
using Mediator;
using Serilog;
using Shared;
using Microsoft.EntityFrameworkCore;
using Traces.Contracts.Features.GetTrace;
using JudgeTemplates.Contracts.Features.InternalGetJudgeTemplates;
using Judge.Data.Models;
using System.Data.Common;

namespace Judge.Features.SetJudgedTraceFeedback
{
    public class SetJudgedTraceFeedbackHandler
        : IRequestHandler<SetJudgedTraceFeedbackRequest, Result<SetJudgedTraceFeedbackResponse>>
    {
        private static readonly ILogger Logger = Log.ForContext<SetJudgedTraceFeedbackHandler>();
        private readonly JudgeDbContext _dbContext;
        private readonly IMediator _mediator;

        public SetJudgedTraceFeedbackHandler(JudgeDbContext dbContext, IMediator mediator)
        {
            _dbContext = dbContext;
            _mediator = mediator;
        }

        public async ValueTask<Result<SetJudgedTraceFeedbackResponse>> Handle(
            SetJudgedTraceFeedbackRequest request,
            CancellationToken cancellationToken
        )
        {
            JudgeRun judgeRun;
            try
            {
                judgeRun = await _dbContext.JudgeRuns.
                    Where(j => j.JudgeRunId == request.JudgeRunId).
                    FirstOrDefaultAsync(
                        cancellationToken
                    );
                if (judgeRun is null)
                {
                    return ErrorCode.EntityNotFound;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error loading judge run {JudgeRunId}", request.JudgeRunId);
                return ErrorCode.DatabaseError;
            }

            var getTraceRequest = new GetTraceQuery
            {
                TraceId = request.TraceId,
                ProjectId = request.ProjectId,
                ProjectVersionId = request.ProjectVersionId,
                UserId = request.UserId
            };

            var getTraceResult = await _mediator.Send(getTraceRequest, cancellationToken);

            if (!getTraceResult.IsSuccess)
            {
                return getTraceResult.ErrorCode;
            }

            var getJudgeTemplateRequest = new InternalGetJudgeTemplatesRequest
            {
                judgeIds = new List<Guid> { request.JudgeTemplateId },
                ProjectId = request.ProjectId,
                ProjectVersionId = request.ProjectVersionId,
                UserId = request.UserId
            };

            var getJudgeTemplateResult = await _mediator.Send(getJudgeTemplateRequest, cancellationToken);

            if (!getJudgeTemplateResult.IsSuccess)
            {
                return getJudgeTemplateResult.ErrorCode;
            }

            JudgedTraceFeedback judgedtrace = new JudgedTraceFeedback
            {
                FeedbackId = Guid.NewGuid(),
                JudgeRunId = request.JudgeRunId,
                JudgeTemplateId = request.JudgeTemplateId,
                TraceId = request.TraceId,
                VerdictFeedback = request.VerdictFeedback,
                ReasoningFeedback = request.ReasoningFeedback,
                ReasoningFeedbackText = request.ReasoningFeedbackText,
                judgeRun = judgeRun
            };

            int changes;
            try
            {
                _dbContext.JudgeTraceFeedbacks.Add(judgedtrace);
                changes = await _dbContext.SaveChangesAsync(cancellationToken);

            }
            catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
            {
                Logger.Error(ex, "Error occurred while saving judged trace feedback.");
                return ErrorCode.DatabaseError;
            }

            if ( changes > 0)
            {
                return new SetJudgedTraceFeedbackResponse
                {
                    JudgedTraceFeedbackId = judgedtrace.FeedbackId
                };
            }

            return ErrorCode.NoChanges;
        }
    }
}
