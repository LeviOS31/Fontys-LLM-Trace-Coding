using Judge.Data;
using Judge.Data.Models;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Shared;

namespace Judge.Features.GetJudgedTraceFeedback
{
    public class GetJudgedTraceFeedbackHandler :
        IRequestHandler<GetJudgedTraceFeedbackRequest, Result<GetJudgedTraceFeedbackResponse>>
    {
        private static readonly ILogger Logger = Log.ForContext<GetJudgedTraceFeedbackHandler>();
        private readonly JudgeDbContext _dbContext;
        private readonly IMediator _mediator;

        public GetJudgedTraceFeedbackHandler(JudgeDbContext dbContext, IMediator mediator)
        {
            _dbContext = dbContext;
            _mediator = mediator;
        }

        public async ValueTask<Result<GetJudgedTraceFeedbackResponse>> Handle(
            GetJudgedTraceFeedbackRequest request,
            CancellationToken cancellationToken
        )
        {
            try
            {
                var judgeRun = await _dbContext.JudgeRuns.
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

            if (request.FeedbackId.HasValue && request.FeedbackId.Value != Guid.Empty)
            {
                return await GetFeedbackById(request, cancellationToken);
            }
            else
            {
                return await GetFeedbackByTraceId(request, cancellationToken);
            }
        }

        private async ValueTask<Result<GetJudgedTraceFeedbackResponse>> GetFeedbackById(
            GetJudgedTraceFeedbackRequest request,
            CancellationToken cancellationToken
        )
        {
            try
            {
                var feedback = await _dbContext.JudgeTraceFeedbacks
                    .Where(f => f.FeedbackId == request.FeedbackId && f.JudgeRunId == request.JudgeRunId)
                    .FirstOrDefaultAsync(cancellationToken);
                if (feedback == null)
                {
                    return ErrorCode.EntityNotFound;
                }
                return new GetJudgedTraceFeedbackResponse
                {
                    JudgedTraceFeedbackId = feedback.FeedbackId,
                    TraceId = feedback.TraceId,
                    JudgeRunId = feedback.JudgeRunId,
                    JudgeTemplateId = feedback.JudgeTemplateId,
                    VerdictFeedback = feedback.VerdictFeedback,
                    ReasoningFeedback = feedback.ReasoningFeedback,
                    ReasoningFeedbackText = feedback.ReasoningFeedbackText
                };
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error occurred while retrieving judged trace feedback with ID {FeedbackId}", request.FeedbackId);
                return ErrorCode.DatabaseError;
            }
        }

        private async ValueTask<Result<GetJudgedTraceFeedbackResponse>> GetFeedbackByTraceId(
            GetJudgedTraceFeedbackRequest request,
            CancellationToken cancellationToken
        )
        {
            try
            {
                var feedback = await _dbContext.JudgeTraceFeedbacks
                    .Where(f => f.TraceId == request.TraceId && f.JudgeRunId == request.JudgeRunId)
                    .FirstOrDefaultAsync(cancellationToken);
                if (feedback == null)
                {
                    return ErrorCode.EntityNotFound;
                }
                return new GetJudgedTraceFeedbackResponse
                {
                    JudgedTraceFeedbackId = feedback.FeedbackId,
                    TraceId = feedback.TraceId,
                    JudgeRunId = feedback.JudgeRunId,
                    JudgeTemplateId = feedback.JudgeTemplateId,
                    VerdictFeedback = feedback.VerdictFeedback,
                    ReasoningFeedback = feedback.ReasoningFeedback,
                    ReasoningFeedbackText = feedback.ReasoningFeedbackText
                };
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error occurred while retrieving judged trace feedback for Trace ID {TraceId}", request.TraceId);
                return ErrorCode.DatabaseError;
            }
        }
    }
}
