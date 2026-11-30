using Judge.Data;
using Mediator;
using Serilog;
using Shared;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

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


    }
}
