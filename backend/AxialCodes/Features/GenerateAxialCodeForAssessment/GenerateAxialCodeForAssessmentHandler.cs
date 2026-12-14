using System.Data.Common;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AxialCodes.Data;
using AxialCodes.Data.Models;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Serilog;
using Projects.Contracts.Features.GetOutputSafetyReviewEnabled;
using Settings.Contracts.Features.GetLlmConfig;
using Shared;
using Shared.Builders;
using Shared.Interfaces;
using Shared.Llm;
using Shared.Models;
using Shared.Services;
using Traces.Contracts.Features.GetTrace;
using Traces.Contracts.Features.GetVersionOpencode;
using AxialCodes.Features.GenerateAxialCodingResult;
using Projects.Contracts.Features.GetAllAssessmentCriteriaOfProject;

namespace AxialCodes.Features.GenerateAxialCodeForAssessment
{
    public class GenerateAxialCodeForAssessmentHandler
        : IRequestHandler<GenerateAxialCodeForAssessmentRequest, Result<GenerateAxialCodeForAssessmentResponse>
    {
        private static readonly Lazy<string> _axialCodingPrompt = new(() =>
            GenerateAxialCodingResultHandler.LoadPrompt("AxialCodes.Resources.Prompts.AxialCodingPrompt.txt")
        );
        private static readonly Lazy<string> _axialCodingWithFeedbackPrompt = new(() =>
            GenerateAxialCodingResultHandler.LoadPrompt("AxialCodes.Resources.Prompts.AxialCodingWithFeedbackPrompt.txt")
        );
        private static readonly Lazy<string> _axialCodingVerificationPrompt = new(() =>
            GenerateAxialCodingResultHandler.LoadPrompt("AxialCodes.Resources.Prompts.AxialCodingVerificationPrompt.txt")
        );
        private static readonly Lazy<string> _negativeExamplePrompt = new(() =>
            GenerateAxialCodingResultHandler.LoadPrompt("AxialCodes.Resources.Prompts.NegativeExamplePrompt.txt")
        );

        private static readonly ILogger logger = Log.ForContext<GenerateAxialCodeForAssessmentHandler>();
        private readonly IMediator _mediator;
        private readonly AxialCodeDbContext _dbContext;
        private readonly IChatClientBuilder _chatClientBuilder;

        public GenerateAxialCodeForAssessmentHandler(AxialCodeDbContext dbContext,
            IMediator mediator,
            IChatClientBuilder chatClientBuilder
        )
        {
            _dbContext = dbContext;
            _mediator = mediator;
            _chatClientBuilder = chatClientBuilder;
        }

        public async ValueTask<Result<GenerateAxialCodeForAssessmentResponse>> Handle(GenerateAxialCodeForAssessmentRequest request, CancellationToken cancellationToken)
        {
            var getAssessmentCriteria = await _mediator.Send(
                    new GetAllAssessmentCriteriaOfProjectQuery
                    {
                        ProjectId = request.ProjectId
                    },
                    cancellationToken
            );

            if (getAssessmentCriteria.IsError)
            {
                return getAssessmentCriteria.ErrorCode!;
            }
            if (getAssessmentCriteria.Value is null)
            {
                return ErrorCode.EntityNotFound;
            }
        }
    }
}
