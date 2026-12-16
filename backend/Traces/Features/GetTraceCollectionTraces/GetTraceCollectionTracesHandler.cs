using System.Data.Common;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Projects.Contracts.Features.GetProject;
using Serilog;
using Shared;
using Traces.Data;
using Traces.Data.Models;
using Traces.Features.GetTraceCollectionTraces.Records;

namespace Traces.Features.GetTraceCollectionTraces;

public class GetTraceCollectionTracesHandler
    : IRequestHandler<GetTraceCollectionTracesQuery, Result<GetTraceCollectionTracesResponse>>
{
    private static readonly ILogger Logger = Log.ForContext<GetTraceCollectionTracesHandler>();
    private readonly TracesDbContext _tracesDbContext;
    private readonly IMediator _mediator;

    public GetTraceCollectionTracesHandler(TracesDbContext tracesDbContext, IMediator mediator)
    {
        _tracesDbContext = tracesDbContext;
        _mediator = mediator;
    }

    public async ValueTask<Result<GetTraceCollectionTracesResponse>> Handle(
        GetTraceCollectionTracesQuery query,
        CancellationToken cancellationToken
    )
    {
        var getProjectResult = await _mediator.Send(
            new GetProjectQuery { ProjectId = query.ProjectId, UserId = query.UserId },
            cancellationToken
        );

        if (!getProjectResult.IsSuccess)
        {
            Logger.Warning(
                "Failed to retrieve project {ProjectId} for user {UserId}. Error: {ErrorCode}",
                query.ProjectId,
                query.UserId,
                getProjectResult.ErrorCode
            );
            return getProjectResult.ErrorCode;
        }

        try
        {
            // The title is the name of the trace's root span (ParentSpanId == null), the same title
            // GetTraceGroupSummaryHandler shows. Selecting only that name lets the database return one row per
            // trace instead of every scope and span of the collection.
            var items = await _tracesDbContext
                .Traces.AsNoTracking()
                .Where(trace =>
                    trace.TraceCollectionId == query.TraceCollectionId
                    && trace.TraceCollection.ProjectVersionId == query.ProjectVersionId
                    && (query.IncludeJudgeOnly || !trace.TraceCollection.IsJudgeOnly)
                )
                .Select(trace => new TraceCollectionTraceItem
                {
                    TraceId = trace.TraceId,
                    Title =
                        trace
                            .TraceScopes.SelectMany(scope => scope.TraceScopeSpans)
                            .Where(span => span.ParentSpanId == null)
                            .Select(span => span.Name)
                            .FirstOrDefault() ?? string.Empty,
                })
                .ToListAsync(cancellationToken);

            return new GetTraceCollectionTracesResponse { Items = items };
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
        {
            Logger.Error(
                ex,
                "Error retrieving traces for collection {TraceCollectionId}",
                query.TraceCollectionId
            );
            return ErrorCode.DatabaseError;
        }
    }
}