using Api.Endpoints.Judge.Dtos;
using Api.Extensions;
using Judge.Features.JudgeTracesForAxialCode;
using Judge.Features.ListJudgeRuns;
using Judge.Features.DeleteJudgeRun;
using Judge.Features.GetJudgeRun;
using Mediator;
using Judge.Features.GetJudgeCollection;
using Judge.Features.GetAllJudgeCollectionsByVersion;
using Judge.Features.DeleteJudgeCollection;
using Judge.Features.UpdateJudgeCollection;
using Judge.Features.UpdateJudgeRunFeedback;
using Judge.Features.SetJudgedTraceFeedback;
using Judge.Features.GetJudgedTraceFeedback;
using Judge.Features.GetJudgedTraceFeedbacksforRun;
using Judge.Features.EditJudgedTraceFeedback;
using Judge.Features.ImproveJudgeTemplateFromFeedback;
using Judge.Features.ReviewUploadedTrace;
using Judge.Features.ListUploadedTraceReviews;

namespace Api.Endpoints.Judge;

public static class JudgeEndpoints
{
    public static void MapJudgeEndpoint(this WebApplication app)
    {
        app.MapPost(
                "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judge",
                async (
                    Guid projectId,
                    Guid projectVersionId,
                    JudgeBodyDto body,
                    IMediator mediator
                ) =>
                {
                    var request = new JudgeTracesForAxialCodeRequest
                    {
                        UserId = new Guid("EC1145A3-869D-4B06-B4AE-7308D85839B7"), // TODO: Get user id from token
                        ProjectId = projectId,
                        ProjectVersionId = projectVersionId,
                        JudgeTemplateIds = body.JudgeTemplateIds,
                        TraceCollectionIds = body.TraceCollectionIds,
                        TraceIds = body.TraceIds,
                        IsEvaluation = body.IsEvaluation,
                        RawLLMOutputIds = body.RawLLMOutputIds,
                    };
                    var result = await mediator.Send(request);

                    return result.ToHttpResult();
                }
            )
            .WithTags("Judge");

        app.MapGet(
                "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judge-traces/{traceCollectionId:guid}/reviews",
                async (
                    Guid projectId,
                    Guid projectVersionId,
                    Guid traceCollectionId,
                    IMediator mediator,
                    CancellationToken cancellationToken
                ) =>
                {
                    var result = await mediator.Send(
                        new ListUploadedTraceReviewsRequest
                        {
                            ProjectId = projectId,
                            ProjectVersionId = projectVersionId,
                            TraceCollectionId = traceCollectionId,
                        },
                        cancellationToken
                    );
                    return result.ToHttpResult();
                }
            )
            .WithTags("Judge")
            .WithSummary("Get reviews for traces uploaded for Judge evaluation");

        app.MapPut(
                "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judge-traces/{traceCollectionId:guid}/reviews/{traceId:guid}",
                async (
                    Guid projectId,
                    Guid projectVersionId,
                    Guid traceCollectionId,
                    Guid traceId,
                    ReviewUploadedTraceDto dto,
                    IMediator mediator,
                    CancellationToken cancellationToken
                ) =>
                {
                    var result = await mediator.Send(
                        new ReviewUploadedTraceRequest
                        {
                            UserId = new Guid("EC1145A3-869D-4B06-B4AE-7308D85839B7"), // TODO: Get user id from token
                            ProjectId = projectId,
                            ProjectVersionId = projectVersionId,
                            TraceCollectionId = traceCollectionId,
                            TraceId = traceId,
                            IsAcceptable = dto.IsAcceptable,
                            Notes = dto.Notes,
                        },
                        cancellationToken
                    );
                    return result.ToHttpResult();
                }
            )
            .WithTags("Judge")
            .WithSummary("Save a review for an uploaded Judge trace");

        app.MapGet(
        "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollections/{judgeCollectionId:guid}/judge-runs",
        async (
            Guid projectId,
            Guid projectVersionId,
            Guid judgeCollectionId,
            IMediator mediator,
            int limit = 20,
            int offset = 0
        ) =>
        {
            var result = await mediator.Send(
                new ListJudgeRunsRequest
                {
                    UserId = new Guid("EC1145A3-869D-4B06-B4AE-7308D85839B7"), // TODO: Get user id from token
                    JudgeCollectionId = judgeCollectionId,
                    Limit = limit,
                    Offset = offset,
                }
            );
            return result.ToHttpResult();
        }
    )
    .WithTags("Judge");

        app.MapGet(
                "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}/judge-runs/{judgeRunId:guid}",
                async (Guid projectId, Guid projectVersionId, Guid judgeCollectionId, Guid judgeRunId, IMediator mediator) =>
                {
                    var result = await mediator.Send(
                        new GetJudgeRunRequest
                        {
                            UserId = new Guid("EC1145A3-869D-4B06-B4AE-7308D85839B7"), // TODO: Get user id from token
                            ProjectId = projectId,
                            ProjectVersionId = projectVersionId,
                            JudgeCollectionId = judgeCollectionId,
                            JudgeRunId = judgeRunId,
                        }
                    );
                    return result.ToHttpResult();
                }
            )
            .WithTags("Judge");

        app.MapDelete(
                "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}/judge-runs/{judgeRunId:guid}",
                async (Guid projectId, Guid projectVersionId, Guid judgeCollectionId, Guid judgeRunId, IMediator mediator) =>
                {
                    var result = await mediator.Send(
                        new DeleteJudgeRunRequest
                        {
                            UserId = new Guid("EC1145A3-869D-4B06-B4AE-7308D85839B7"), // TODO: Get user id from token
                            ProjectId = projectId,
                            ProjectVersionId = projectVersionId,
                            JudgeCollectionId = judgeCollectionId,
                            JudgeRunId = judgeRunId,
                        }
                    );
                    return result.ToHttpResult();
                }
            )
            .WithTags("Judge");
        app.MapGet(
            "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}",
            async (Guid projectId, Guid projectVersionId, Guid judgeCollectionId, IMediator mediator) =>
            {
                var result = await mediator.Send(
                    new GetJudgeCollectionRequest
                    {
                        ProjectId = projectId,
                        VersionId = projectVersionId,
                        JudgeCollectionId = judgeCollectionId,
                    }
                );
                return result.ToHttpResult();
            }
            )
            .WithTags("Judge");

        app.MapGet(
            "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection",
            async (Guid projectId, Guid projectVersionId, IMediator mediator, bool isEvaluation = true) =>
            {
                var result = await mediator.Send(
                    new GetAllJudgeCollectionsByVersionRequest
                    {
                        ProjectId = projectId,
                        VersionId = projectVersionId,
                        IsEvaluation = isEvaluation,
                    }
                );
                return result.ToHttpResult();
            }
            )
            .WithTags("Judge");

        app.MapPut(
                "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}",
                async Task<IResult> (
                    Guid projectId,
                    Guid projectVersionId,
                    Guid judgeCollectionId,
                    UpdateJudgeCollectionDto dto,
                    IMediator mediator,
                    CancellationToken cancellationToken
                ) =>
                {
                    var result = await mediator.Send(
                        new UpdateJudgeCollectionRequest
                        {
                            ProjectId = projectId,
                            ProjectVersionId = projectVersionId,
                            JudgeCollectionId = judgeCollectionId,
                            Name = dto.Name,
                        },
                        cancellationToken
                    );

                    return result.ToHttpResult();
                }
            )
            .WithTags("Judge")
            .WithName("UpdateJudgeCollection")
            .WithSummary("Update the name of a judge collection")
            .Produces<UpdateJudgeCollectionResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);


        app.MapPut(
            "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}/judge-runs/{judgeRunId:guid}/feedback",
            async (Guid projectId, Guid projectVersionId, Guid judgeCollectionId, Guid judgeRunId, UpdateJudgeRunFeedbackDto dto, IMediator mediator) =>
            {
                var result = await mediator.Send(
                    new UpdateJudgeRunFeedbackRequest
                    {
                        UserId = new Guid("EC1145A3-869D-4B06-B4AE-7308D85839B7"), // TODO: Get user id from token
                        ProjectId = projectId,
                        ProjectVersionId = projectVersionId,
                        JudgeCollectionId = judgeCollectionId,
                        JudgeRunId = judgeRunId,
                        Feedback = dto.Feedback,
                    }
                );
                return result.ToHttpResult();
            }
        )
        .WithTags("Judge");

        app.MapDelete(
            "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}",
            async (Guid projectId, Guid projectVersionId, Guid judgeCollectionId, IMediator mediator) =>
            {
                var result = await mediator.Send(
                    new DeleteJudgeCollectionRequest
                    {
                        ProjectId = projectId,
                        ProjectVersionId = projectVersionId,
                        JudgeCollectionId = judgeCollectionId,
                    }
                );
                return result.ToHttpResult();
            }
            )
            .WithTags("Judge");

        app.MapPost(
            "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}/judge-runs/{judgeRunId:guid}/feedback",
            async (Guid projectId, Guid projectVersionId, Guid judgeCollectionId, Guid judgeRunId, SetJudgedTraceFeedbackDto dto, IMediator mediator) =>
            {
                var result = await mediator.Send(
                    new SetJudgedTraceFeedbackRequest
                    {
                        UserId = new Guid("EC1145A3-869D-4B06-B4AE-7308D85839B7"),
                        ProjectId = projectId,
                        ProjectVersionId = projectVersionId,
                        JudgeRunId = judgeRunId,
                        JudgeTemplateId = dto.JudgeTemplateId,
                        TraceId = dto.TraceId,
                        VerdictFeedback = dto.VerdictFeedback,
                        ReasoningFeedback = dto.ReasoningFeedback,
                        ReasoningFeedbackText = dto.ReasoningFeedbackText
                    }
                );
                return result.ToHttpResult();
            }
            )
            .WithTags("Judge");
        
        app.MapGet(
            "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}/judge-runs/{judgeRunId:guid}/feedback/{feedbackId:guid}",
            async (Guid projectId, Guid projectVersionId, Guid judgeCollectionId, Guid judgeRunId, Guid feedbackId, IMediator mediator) =>
            {
                var result = await mediator.Send(
                    new GetJudgedTraceFeedbackRequest
                    {
                        JudgeRunId = judgeRunId,
                        FeedbackId = feedbackId
                    }
                );
                return result.ToHttpResult();
            }
            )
            .WithTags("Judge");
        app.MapGet(
            "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}/judge-runs/{judgeRunId:guid}/trace/{traceId:guid}/feedback",
            async (Guid projectId, Guid projectVersionId, Guid judgeCollectionId, Guid judgeRunId, Guid traceId, IMediator mediator) =>
            {
                var result = await mediator.Send(
                    new GetJudgedTraceFeedbackRequest
                    {
                        JudgeRunId = judgeRunId,
                        TraceId = traceId
                    }
                );
                return result.ToHttpResult();
            }
            )
            .WithTags("Judge");

        app.MapGet(
            "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}/judge-runs/{judgeRunId:guid}/feedback",
            async (Guid projectId, Guid projectVersionId, Guid judgeCollectionId, Guid judgeRunId, IMediator mediator) =>
            {
                var result = await mediator.Send(
                    new GetJudgedTraceFeedbacksforRunRequest
                    {
                        RunId = judgeRunId,
                        ProjectId = projectId,
                        VersionId = projectVersionId,
                    }
                );
                return result.ToHttpResult();
            }
            )
            .WithTags("Judge");

        app.MapPut(
            "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}/judge-runs/{judgeRunId:guid}/trace/{traceId:guid}/feedback/{feedbackId:guid}",
            async (Guid projectId, Guid projectVersionId, Guid judgeCollectionId, Guid judgeRunId, Guid traceId, Guid feedbackId, EditJudgedTraceFeedbackDto dto, IMediator mediator) =>
            {
                var result = await mediator.Send(
                    new EditJudgedTraceFeedbackRequest
                    {
                        JudgedTraceFeedbackId = feedbackId,
                        TraceId = traceId,
                        JudgeRunId = judgeRunId,
                        VerdictFeedback = dto.VerdictFeedback,
                        ReasoningFeedback = dto.ReasoningFeedback,
                        ReasoningFeedbackText = dto.ReasoningFeedbackText
                    }
                );
                return result.ToHttpResult();
            }
            )
            .WithTags("Judge");

        app.MapPost(
            "/v1/projects/{projectId:guid}/versions/{projectVersionId:guid}/judgecollection/{judgeCollectionId:guid}/judge-runs/{judgeRunId:guid}/improve-template",
            async (
                Guid projectId,
                Guid projectVersionId,
                Guid judgeCollectionId,
                Guid judgeRunId,
                ImproveJudgeTemplateDto dto,
                IMediator mediator,
                CancellationToken cancellationToken
            ) =>
            {
                var result = await mediator.Send(
                    new ImproveJudgeTemplateFromFeedbackRequest
                    {
                        UserId = new Guid("EC1145A3-869D-4B06-B4AE-7308D85839B7"), // TODO: Get user id from token
                        ProjectId = projectId,
                        ProjectVersionId = projectVersionId,
                        JudgeCollectionId = judgeCollectionId,
                        JudgeRunId = judgeRunId,
                        JudgeTemplateId = dto.JudgeTemplateId,
                    },
                    cancellationToken
                );
                return result.ToHttpResult();
            }
        )
        .WithTags("Judge");
    }
}
   