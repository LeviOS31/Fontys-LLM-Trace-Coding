using Judge.Data;
using Judge.Data.Models;
using Judge.Features.GetJudgeCollection;
using Mediator;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Projects.Contracts.Features.GetAllProjectVersions;
using Shared;
using Shouldly;

namespace Judge.Tests.Features.GetJudgeCollection;

public class GetJudgeCollectionHandlerTests
{
    private static readonly Guid _collectionId = Guid.NewGuid();
    private static readonly Guid _projectId = Guid.NewGuid();
    private static readonly Guid _versionId = Guid.NewGuid();

    private static DbContextOptions<JudgeDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<JudgeDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    private static async Task<JudgeDbContext> CreateContext(bool includeCollection = true)
    {
        var context = new JudgeDbContext(CreateOptions());
        if (includeCollection)
        {
            context.JudgeCollections.Add(
                new Judge.Data.Models.JudgeCollection
                {
                    JudgeCollectionId = _collectionId,
                    ProjectVersionId = _versionId,
                    Name = "Collection",
                    CreatedAt = DateTimeOffset.UtcNow,
                    IsEvaluation = true,
                }
            );
            await context.SaveChangesAsync();
        }

        return context;
    }

    private static IMediator CreateMediator(params Guid[] versions)
    {
        var mediator = Substitute.For<IMediator>();
        mediator
            .Send(Arg.Any<GetAllProjectVersionsQuery>(), Arg.Any<CancellationToken>())
            .Returns(
                new GetAllProjectVersionsResponse
                {
                    Versions = versions
                        .Select(id => new GetAllProjectVersionsResponse.ProjectVersionSummary
                        {
                            VersionId = id,
                            ProjectId = _projectId,
                            Name = "Version",
                            Description = "Test",
                        })
                        .ToList(),
                }
            );
        return mediator;
    }

    private static GetJudgeCollectionRequest CreateRequest() =>
        new() { JudgeCollectionId = _collectionId, ProjectId = _projectId, VersionId = _versionId };

    [Fact]
    public async Task WhenCollectionExists_ReturnsCollectionDetails()
    {
        await using var context = await CreateContext();
        var handler = new GetJudgeCollectionHandler(context, CreateMediator(_versionId));

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value!.JudgeCollectionId.ShouldBe(_collectionId);
        result.Value.Name.ShouldBe("Collection");
        result.Value.VersionId.ShouldBe(_versionId);
    }

    [Fact]
    public async Task WhenVersionIsNotAccessible_ReturnsNotFound()
    {
        await using var context = await CreateContext();
        var handler = new GetJudgeCollectionHandler(context, CreateMediator(Guid.NewGuid()));

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
    }

    [Fact]
    public async Task WhenCollectionDoesNotExist_ReturnsNotFound()
    {
        await using var context = await CreateContext(includeCollection: false);
        var handler = new GetJudgeCollectionHandler(context, CreateMediator(_versionId));

        var result = await handler.Handle(CreateRequest(), CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
    }
}
