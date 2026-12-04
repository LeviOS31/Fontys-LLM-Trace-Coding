using System.Data.Common;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Projects.Contracts.Features.GetOutputSafetyReviewEnabled;
using Projects.Data;
using Projects.Data.Models;
using Serilog;
using Shared;
using Shared.Extensions;

namespace Projects.Features.GetOutputSafetyReviewEnabled;

public sealed class GetOutputSafetyReviewEnabledHandler
    : IRequestHandler<GetOutputSafetyReviewEnabledQuery, Result<bool>>
{
    private static readonly ILogger Logger = Log.ForContext<GetOutputSafetyReviewEnabledHandler>();
    private readonly ProjectDbContext _projectDbContext;

    public GetOutputSafetyReviewEnabledHandler(ProjectDbContext projectDbContext)
    {
        _projectDbContext = projectDbContext;
    }

    public async ValueTask<Result<bool>> Handle(
        GetOutputSafetyReviewEnabledQuery query,
        CancellationToken cancellationToken
    )
    {
        Project? project;
        try
        {
            project = await _projectDbContext
                .Projects.AsNoTracking()
                .FirstOrDefaultAsync(p => p.ProjectId == query.ProjectId, cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException or InvalidOperationException)
        {
            Logger.Error(ex, "Error retrieving project {ProjectId}", query.ProjectId);
            return ErrorCode.DatabaseError;
        }

        if (project is null)
        {
            return ErrorCode.EntityNotFound;
        }

        if (!project.HasAccess(query.UserId))
        {
            return ErrorCode.NoPermission;
        }

        return project.OutputSafetyReviewEnabled;
    }
}