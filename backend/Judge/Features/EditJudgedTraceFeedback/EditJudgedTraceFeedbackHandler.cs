using Judge.Data;
using Mediator;
using Serilog;
using Shared;
using Microsoft.EntityFrameworkCore;

namespace Judge.Features.EditJudgedTraceFeedback
{
    public class EditJudgedTraceFeedbackHandler :
        IRequestHandler<EditJudgedTraceFeedbackRequest, Result<EditJudgedTraceFeedbackResponse>>
    {
        private static readonly ILogger logger = Log.ForContext<EditJudgedTraceFeedbackHandler>();
        private readonly JudgeDbContext _dbContext;
        private readonly IMediator _mediator;

        public EditJudgedTraceFeedbackHandler(JudgeDbContext dbContext, IMediator mediator)
        {
            _dbContext = dbContext;
            _mediator = mediator;
        }

        public async ValueTask<Result<EditJudgedTraceFeedbackResponse>> Handle(
            EditJudgedTraceFeedbackRequest request,
            CancellationToken cancellationToken
        )
        {
            try
            {
                var judgedtracefeedback = await _dbContext.JudgeTraceFeedbacks.
                    Where(
                    j => j.FeedbackId == request.JudgedTraceFeedbackId &&
                    j.TraceId == request.TraceId &&
                    j.JudgeRunId == request.JudgeRunId).
                    FirstOrDefaultAsync(cancellationToken);

                if (judgedtracefeedback is null)
                {
                    return ErrorCode.EntityNotFound;
                }

                judgedtracefeedback.VerdictFeedback = request.VerdictFeedback;
                judgedtracefeedback.ReasoningFeedback = request.ReasoningFeedback;
                judgedtracefeedback.ReasoningFeedbackText = request.ReasoningFeedbackText;

                await _dbContext.SaveChangesAsync(cancellationToken);
                return new EditJudgedTraceFeedbackResponse
                {
                    JudgedTraceId = judgedtracefeedback.FeedbackId,
                    VerdictFeedback = judgedtracefeedback.VerdictFeedback,
                    ReasoningFeedback = judgedtracefeedback.ReasoningFeedback,
                    ReasoningFeedbackText = judgedtracefeedback.ReasoningFeedbackText
                };
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Error while editing judged trace feedback");
                return ErrorCode.DatabaseError;
            }
        }
    }
}
