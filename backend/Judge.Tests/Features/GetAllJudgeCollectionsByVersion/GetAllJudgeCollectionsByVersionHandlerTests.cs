using Judge.Data;
using Judge.Features.GetAllJudgeCollectionsByVersion;
using Mediator;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Projects.Contracts.Features.GetAllProjectVersions;
using Shared;
using Shouldly;

namespace Judge.Tests.Features.GetAllJudgeCollectionsByVersion;

public class GetAllJudgeCollectionsByVersionHandlerTests
{
    private static readonly Guid _projectId = Guid.NewGuid();
    private static readonly Guid _versionId = Guid.NewGuid();

    private static DbContextOptions<JudgeDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<JudgeDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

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

    [Fact]
    public async Task WhenCollectionsExist_ReturnsFilteredCollectionsAndAggregatedRunCounts()
    {
        var collectionId = Guid.NewGuid();
        var context = new JudgeDbContext(CreateOptions());
        context.JudgeCollections.AddRange(
            new Judge.Data.Models.JudgeCollection
            {
                JudgeCollectionId = collectionId,
                ProjectVersionId = _versionId,
                Name = "Evaluation",
                CreatedAt = DateTimeOffset.UtcNow,
                IsEvaluation = true,
            },
            new Judge.Data.Models.JudgeCollection
            {
                JudgeCollectionId = Guid.NewGuid(),
                ProjectVersionId = _versionId,
                Name = "Not an evaluation",
                CreatedAt = DateTimeOffset.UtcNow,
                IsEvaluation = false,
            }
        );
        context.JudgeRuns.AddRange(
            new()
            {
                JudgeRunId = Guid.NewGuid(),
                JudgeCollectionId = collectionId,
                ResultsJson = "[]",
                CreatedAt = DateTimeOffset.UtcNow,
                TotalCount = 4,
                TrueCount = 3,
                FalseCount = 1,
                FailedCount = 0,
            },
            new()
            {
                JudgeRunId = Guid.NewGuid(),
                JudgeCollectionId = collectionId,
                ResultsJson = "[]",
                CreatedAt = DateTimeOffset.UtcNow,
                TotalCount = 2,
                TrueCount = 1,
                FalseCount = 1,
                FailedCount = 0,
            }
        );
        await context.SaveChangesAsync();
        await using (context)
        {
            var handler = new GetAllJudgeCollectionsByVersionHandler(context, CreateMediator(_versionId));

            var result = await handler.Handle(
                new GetAllJudgeCollectionsByVersionRequest { ProjectId = _projectId, VersionId = _versionId },
                CancellationToken.None
            );

            result.IsSuccess.ShouldBeTrue();
            var collection = result.Value!.JudgeCollections.Single();
            collection.JudgeCollectionId.ShouldBe(collectionId);
            collection.RunCount.ShouldBe(2);
            collection.TraceCount.ShouldBe(6);
            collection.SuccesCount.ShouldBe(4);
            collection.FailCount.ShouldBe(2);
        }
    }

    private static Judge.Data.Models.JudgeCollection Collection(Guid id, string name) =>
        new()
        {
            JudgeCollectionId = id,
            ProjectVersionId = _versionId,
            Name = name,
            CreatedAt = DateTimeOffset.UtcNow,
            IsEvaluation = true,
        };

    private static Judge.Data.Models.JudgeRun Run(Guid collectionId, int total, int trueCount) =>
        new()
        {
            JudgeRunId = Guid.NewGuid(),
            JudgeCollectionId = collectionId,
            ResultsJson = "[]",
            CreatedAt = DateTimeOffset.UtcNow,
            TotalCount = total,
            TrueCount = trueCount,
            FalseCount = total - trueCount,
            FailedCount = 0,
        };

    [Fact]
    public async Task WhenSeveralCollectionsHaveRuns_EachCollectionCountsOnlyItsOwnRuns()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        await using var context = new JudgeDbContext(CreateOptions());
        context.JudgeCollections.AddRange(Collection(firstId, "First"), Collection(secondId, "Second"));
        context.JudgeRuns.AddRange(Run(firstId, 3, 2), Run(secondId, 5, 1), Run(secondId, 1, 1), Run(secondId, 2, 0));
        await context.SaveChangesAsync();
        var handler = new GetAllJudgeCollectionsByVersionHandler(context, CreateMediator(_versionId));

        var result = await handler.Handle(
            new GetAllJudgeCollectionsByVersionRequest { ProjectId = _projectId, VersionId = _versionId },
            CancellationToken.None
        );

        result.IsSuccess.ShouldBeTrue();
        var first = result.Value!.JudgeCollections.Single(c => c.JudgeCollectionId == firstId);
        first.RunCount.ShouldBe(1);
        first.TraceCount.ShouldBe(3);
        first.SuccesCount.ShouldBe(2);
        first.FailCount.ShouldBe(1);
        var second = result.Value.JudgeCollections.Single(c => c.JudgeCollectionId == secondId);
        second.RunCount.ShouldBe(3);
        second.TraceCount.ShouldBe(8);
        second.SuccesCount.ShouldBe(2);
        second.FailCount.ShouldBe(6);
    }

    [Fact]
    public async Task WhenCollectionHasNoRuns_ReturnsZeroCounts()
    {
        var collectionId = Guid.NewGuid();
        await using var context = new JudgeDbContext(CreateOptions());
        context.JudgeCollections.Add(Collection(collectionId, "Empty"));
        await context.SaveChangesAsync();
        var handler = new GetAllJudgeCollectionsByVersionHandler(context, CreateMediator(_versionId));

        var result = await handler.Handle(
            new GetAllJudgeCollectionsByVersionRequest { ProjectId = _projectId, VersionId = _versionId },
            CancellationToken.None
        );

        result.IsSuccess.ShouldBeTrue();
        var collection = result.Value!.JudgeCollections.Single();
        collection.Name.ShouldBe("Empty");
        collection.RunCount.ShouldBe(0);
        collection.TraceCount.ShouldBe(0);
        collection.SuccesCount.ShouldBe(0);
        collection.FailCount.ShouldBe(0);
    }

    [Fact]
    public async Task WhenVersionIsNotAccessible_ReturnsNotFound()
    {
        await using var context = new JudgeDbContext(CreateOptions());
        var handler = new GetAllJudgeCollectionsByVersionHandler(context, CreateMediator(Guid.NewGuid()));

        var result = await handler.Handle(
            new GetAllJudgeCollectionsByVersionRequest { ProjectId = _projectId, VersionId = _versionId },
            CancellationToken.None
        );

        result.IsSuccess.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.EntityNotFound);
    }
}
