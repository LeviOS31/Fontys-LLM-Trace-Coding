using Microsoft.EntityFrameworkCore;
using MockQueryable.NSubstitute;
using NSubstitute;
using Projects.Contracts.Features.GetOutputSafetyReviewEnabled;
using Projects.Data;
using Projects.Data.Models;
using Projects.Features.GetOutputSafetyReviewEnabled;
using Shared;
using Shouldly;
using Xunit;

namespace Projects.Tests.Features.GetOutputSafetyReviewEnabled;

public class GetOutputSafetyReviewEnabledHandlerTests
{
    private static readonly Guid ProjectId = new("68DF6625-60EA-4E0A-8F29-29DE14197024");
    private static readonly Guid UserId = new("CE97539F-4189-44FC-A87F-CFA3EDB177ED");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReturnsTheProjectSetting(bool enabled)
    {
        var project = new Project
        {
            ProjectId = ProjectId,
            UserId = UserId,
            Name = "Research",
            Description = "Description",
            OutputSafetyReviewEnabled = enabled,
        };
        var context = Substitute.For<ProjectDbContext>(new DbContextOptionsBuilder<ProjectDbContext>().Options);
        var mockSet = new List<Project> { project }.BuildMockDbSet();
        context.Projects.Returns(mockSet);
        var handler = new GetOutputSafetyReviewEnabledHandler(context);

        var result = await handler.Handle(
            new GetOutputSafetyReviewEnabledQuery { ProjectId = ProjectId, UserId = UserId },
            CancellationToken.None
        );

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(enabled);
    }

    [Fact]
    public async Task WhenProjectBelongsToAnotherUser_ReturnsNoPermission()
    {
        var project = new Project
        {
            ProjectId = ProjectId,
            UserId = Guid.NewGuid(),
            Name = "Research",
            Description = "Description",
        };
        var context = Substitute.For<ProjectDbContext>(new DbContextOptionsBuilder<ProjectDbContext>().Options);
        var mockSet = new List<Project> { project }.BuildMockDbSet();
        context.Projects.Returns(mockSet);
        var handler = new GetOutputSafetyReviewEnabledHandler(context);

        var result = await handler.Handle(
            new GetOutputSafetyReviewEnabledQuery { ProjectId = ProjectId, UserId = UserId },
            CancellationToken.None
        );

        result.IsError.ShouldBeTrue();
        result.ErrorCode.ShouldBe(ErrorCode.NoPermission);
    }
}