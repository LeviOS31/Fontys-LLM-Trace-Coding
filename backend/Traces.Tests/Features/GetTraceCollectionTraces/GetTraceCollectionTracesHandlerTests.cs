using Mediator;
using Microsoft.EntityFrameworkCore;
using MockQueryable.NSubstitute;
using NSubstitute;
using Projects.Contracts.Features.GetAllProjectVersions;
using Projects.Contracts.Features.GetProject;
using Shared;
using Shouldly;
using Traces.Data;
using Traces.Data.Models;
using Traces.Enums;
using Traces.Features.GetTraceCollectionTraces;

namespace Traces.Tests.Features.GetTraceCollectionTraces;

public class GetTraceCollectionTracesHandlerTests
{
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly Guid _versionId = Guid.NewGuid();
    private readonly Guid _collectionId = Guid.NewGuid();

    private TraceCollection Collection(Guid id, Guid versionId) =>
        new()
        {
            TraceCollectionId = id,
            ProjectVersionId = versionId,
            Name = "Collection",
            CreatedAt = DateTime.UtcNow,
            Traces = new List<Trace>(),
        };

    private static TraceScopeSpan Span(Guid scopeId, string name, Guid? parentSpanId) =>
        new()
        {
            TraceScopeSpanId = Guid.NewGuid(),
            TraceScopeId = scopeId,
            ParentSpanId = parentSpanId,
            Name = name,
            StartTimeUnixNano = 0,
            EndTimeUnixNano = 1,
            SpanKind = SpanKind.Internal,
            SpanAttributes = new List<SpanAttribute>(),
            SpanEvents = new List<SpanEvent>(),
        };

    private static Trace Trace(Guid traceId, TraceCollection collection, params TraceScopeSpan[][] scopes) =>
        new()
        {
            TraceId = traceId,
            TraceCollectionId = collection.TraceCollectionId,
            TraceCollection = collection,
            UpdatedAt = DateTime.UtcNow,
            TraceResources = new List<TraceResource>(),
            TraceScopes = scopes
                .Select(spans => new TraceScope
                {
                    TraceScopeId = spans.Length > 0 ? spans[0].TraceScopeId : Guid.NewGuid(),
                    TraceId = traceId,
                    Name = "scope",
                    Version = "1",
                    TraceScopeSpans = spans.ToList(),
                })
                .ToList(),
        };

    private static TracesDbContext Context(List<Trace> traces)
    {
        var traceSet = traces.BuildMockDbSet();
        var context = Substitute.For<TracesDbContext>(new DbContextOptionsBuilder<TracesDbContext>().Options);
        context.Traces.Returns(traceSet);
        return context;
    }

    private IMediator Mediator()
    {
        var mediator = Substitute.For<IMediator>();
        mediator
            .Send(Arg.Any<GetProjectQuery>(), Arg.Any<CancellationToken>())
            .Returns(
                new GetProjectResponse
                {
                    ProjectId = _projectId,
                    Name = "Project",
                    Description = "Project",
                    Versions =
                    [
                        new GetAllProjectVersionsResponse.ProjectVersionSummary
                        {
                            VersionId = _versionId,
                            Name = "Version",
                            Description = "Version",
                            ProjectId = _projectId,
                        },
                    ],
                    AssessmentCriteria = [],
                }
            );
        return mediator;
    }

    private GetTraceCollectionTracesQuery Query() =>
        new()
        {
            ProjectId = _projectId,
            UserId = Guid.NewGuid(),
            ProjectVersionId = _versionId,
            TraceCollectionId = _collectionId,
        };

    [Fact]
    public async Task ReturnsEachTraceWithTheNameOfItsRootSpanAsTitle()
    {
        var collection = Collection(_collectionId, _versionId);
        var traceId = Guid.NewGuid();
        var scopeId = Guid.NewGuid();
        var rootId = Guid.NewGuid();
        var traces = new List<Trace>
        {
            Trace(
                traceId,
                collection,
                [Span(scopeId, "vector_search", rootId), Span(scopeId, "rag_query_workflow", null)]
            ),
        };
        var handler = new GetTraceCollectionTracesHandler(Context(traces), Mediator());

        var result = await handler.Handle(Query(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var item = result.Value!.Items.ShouldHaveSingleItem();
        item.TraceId.ShouldBe(traceId);
        item.Title.ShouldBe("rag_query_workflow");
    }

    [Fact]
    public async Task FindsTheRootSpanInALaterScope()
    {
        var collection = Collection(_collectionId, _versionId);
        var firstScope = Guid.NewGuid();
        var secondScope = Guid.NewGuid();
        var traces = new List<Trace>
        {
            Trace(
                Guid.NewGuid(),
                collection,
                [Span(firstScope, "child", Guid.NewGuid())],
                [Span(secondScope, "root", null)]
            ),
        };
        var handler = new GetTraceCollectionTracesHandler(Context(traces), Mediator());

        var result = await handler.Handle(Query(), CancellationToken.None);

        result.Value!.Items.ShouldHaveSingleItem().Title.ShouldBe("root");
    }

    [Fact]
    public async Task WhenATraceHasNoRootSpan_ItsTitleIsEmpty()
    {
        var collection = Collection(_collectionId, _versionId);
        var scopeId = Guid.NewGuid();
        var traces = new List<Trace>
        {
            Trace(Guid.NewGuid(), collection, [Span(scopeId, "orphan", Guid.NewGuid())]),
            Trace(Guid.NewGuid(), collection),
        };
        var handler = new GetTraceCollectionTracesHandler(Context(traces), Mediator());

        var result = await handler.Handle(Query(), CancellationToken.None);

        result.Value!.Items.Count.ShouldBe(2);
        result.Value.Items.ShouldAllBe(item => item.Title == string.Empty);
    }

    [Fact]
    public async Task OnlyReturnsTracesOfTheRequestedCollectionAndVersion()
    {
        var requested = Collection(_collectionId, _versionId);
        var otherCollection = Collection(Guid.NewGuid(), _versionId);
        var sameIdOtherVersion = Collection(_collectionId, Guid.NewGuid());
        var wantedId = Guid.NewGuid();
        var traces = new List<Trace>
        {
            Trace(wantedId, requested),
            Trace(Guid.NewGuid(), otherCollection),
            Trace(Guid.NewGuid(), sameIdOtherVersion),
        };
        var handler = new GetTraceCollectionTracesHandler(Context(traces), Mediator());

        var result = await handler.Handle(Query(), CancellationToken.None);

        result.Value!.Items.ShouldHaveSingleItem().TraceId.ShouldBe(wantedId);
    }
}
