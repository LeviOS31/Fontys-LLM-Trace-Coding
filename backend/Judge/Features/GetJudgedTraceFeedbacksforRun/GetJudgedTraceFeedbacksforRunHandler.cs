using Judge.Data;
using Judge.Features.GetJudgeCollection;
using Mediator;
using Serilog;
using Shared;
using Microsoft.EntityFrameworkCore;
using Judge.Features.GetJudgedTraceFeedback;

namespace Judge.Features.GetJudgedTraceFeedbacksforRun
{
    public class GetJudgedTraceFeedbacksforRunHandler :
        IRequestHandler<GetJudgedTraceFeedbacksforRunRequest, Result<GetJudgedTraceFeedbacksforRunResponse>>
    {
        private static readonly ILogger logger = Log.ForContext<GetJudgedTraceFeedbacksforRunHandler>();
        private readonly JudgeDbContext _dbContext;
        private readonly IMediator _mediator;

        public GetJudgedTraceFeedbacksforRunHandler(JudgeDbContext dbContext, IMediator mediator)
        {
            _dbContext = dbContext;
            _mediator = mediator;
        }

        public async ValueTask<Result<GetJudgedTraceFeedbacksforRunResponse>> Handle(
            GetJudgedTraceFeedbacksforRunRequest request,
            CancellationToken cancellationToken
        )
        {
            try
            {
                var judgerun = await _dbContext.JudgeRuns
                    .Where(r => r.JudgeRunId == request.RunId)
                    .FirstOrDefaultAsync(cancellationToken);

                if (judgerun == null)
                {
                    return ErrorCode.EntityNotFound;
                }

                var judgecollectionrequest = new GetJudgeCollectionRequest
                {
                    ProjectId = request.ProjectId,
                    VersionId = request.VersionId,
                    JudgeCollectionId = judgerun.JudgeCollectionId
                };

                var judgecollectionresult = await _mediator.Send(judgecollectionrequest, cancellationToken);

                if (!judgecollectionresult.IsSuccess)
                {
                    return judgecollectionresult.ErrorCode;
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Error while getting judged trace feedbacks for run {RunId}", request.RunId);
                return ErrorCode.DatabaseError;
            }

            try
            {
                var judgedtracefeedbacks = await _dbContext.JudgeTraceFeedbacks
                    .Where(f => f.JudgeRunId == request.RunId)
                    .ToListAsync(cancellationToken);

                if (judgedtracefeedbacks == null || !judgedtracefeedbacks.Any())
                {
                    return ErrorCode.EntityNotFound;
                }

                return new GetJudgedTraceFeedbacksforRunResponse
                {
                    JudgedTraceFeedbacks = judgedtracefeedbacks.Select(f => new GetJudgedTraceFeedbackResponse
                    {
                        JudgedTraceFeedbackId = f.FeedbackId,
                        JudgeRunId = f.JudgeRunId,
                        TraceId = f.TraceId,
                        JudgeTemplateId = f.JudgeTemplateId,
                        VerdictFeedback = f.VerdictFeedback,
                        ReasoningFeedback = f.ReasoningFeedback,
                        ReasoningFeedbackText = f.ReasoningFeedbackText
                    })
                };
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Error while getting judged trace feedbacks for run {RunId}", request.RunId);
                return ErrorCode.DatabaseError;

            }
        }
    }
}
