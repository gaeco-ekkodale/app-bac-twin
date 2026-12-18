// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Api.Messaging;
using Gaeco.BacTwin.Api.Services;
using Gaeco.BacTwin.Domain.Bactwin;
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.BacTwin.Domain.Models;
using Gaeco.BacTwin.Domain.Repositories;
using Gaeco.Graph.Contracts;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gaeco.BacTwin.Api.Tests.Unit;

/// <summary>The save path against an in-memory graph: what reaches the inbox.</summary>
public class DataPointServiceTests
{
    private static readonly GraphVocabulary Vocabulary = new();
    private static readonly Actor User = new("user", "sub");

    private readonly FakeProjection _graph = new();
    private readonly FakeWriter _writer = new();
    private readonly DataPointService _service;
    private readonly GraphNode _space;

    public DataPointServiceTests()
    {
        _space = _graph.Add(Vocabulary.SpaceClass);
        var projection = (IProjectionRepository)_graph;
        _service = new DataPointService(projection, new FakeAudits(), _writer, new LocationService(projection, Vocabulary),
            new OperatorSpecService(new FakeSpecs(), projection, Vocabulary, TimeProvider.System), Vocabulary,
            Scope(Guid.NewGuid()), TimeProvider.System, NullLogger<DataPointService>.Instance);
    }

    private static GraphScope Scope(Guid useCaseId)
    {
        var scope = new GraphScope();
        scope.Use(useCaseId);
        return scope;
    }

    [Fact]
    public async Task EditingAnotherNodeThanADataPoint_SendsNothing()
    {
        // An edit with a changed BAS deletes the edited node; a room passed as the edited node must not be deleted.
        var ex = await Should.ThrowAsync<DataPointException>(
            _service.SaveAsync(_space.Id, BasCodecTests.Example(), editedNodeId: _space.Id, User, CancellationToken.None));

        ex.StatusCode.ShouldBe(404);
        _writer.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task EditingADataPointWithAChangedBas_ReplacesIt()
    {
        var old = _graph.Add(BactwinVocabulary.DataPoint);
        _graph.Link(old.Id, _space.Id);

        var result = await _service.SaveAsync(_space.Id, BasCodecTests.Example(), editedNodeId: old.Id, User, CancellationToken.None);

        result.Status.ShouldBe("replaced");
        _writer.Events.OfType<NodeDeleted>().ShouldHaveSingleItem().NodeId.ShouldBe(old.Id.ToString());
        _writer.Events.OfType<NodeUpserted>().ShouldAllBe(e => e.Classification == BactwinVocabulary.DataPoint);
    }

    [Fact]
    public async Task ASpaceOfAModelWithASite_ResolvesToThePortfolioBuildingAndItsCode()
    {
        var project = _graph.Add(Vocabulary.IfcProjectClass);
        var site = _graph.Add(Vocabulary.IfcSiteClass);
        var ifcBuilding = _graph.Add(Vocabulary.IfcBuildingClass);
        var storey = _graph.Add(Vocabulary.StoreyClass);
        var building = _graph.Add(Vocabulary.BuildingClasses[0]);
        building.Properties[Vocabulary.BuildingCodeProperty] = "B-01";
        _graph.Relate(project.Id, Vocabulary.AggregatesRelation, site.Id);
        _graph.Relate(site.Id, Vocabulary.AggregatesRelation, ifcBuilding.Id);
        _graph.Relate(ifcBuilding.Id, Vocabulary.AggregatesRelation, storey.Id);
        _graph.Relate(storey.Id, Vocabulary.AggregatesRelation, _space.Id);
        _graph.Relate(building.Id, Vocabulary.BuildingToModelRelations[0], ifcBuilding.Id);

        var (location, _) = await _service.ResolveTargetAsync(_space.Id, CancellationToken.None);

        location.IfcBuilding!.Id.ShouldBe(ifcBuilding.Id);
        location.Building!.Id.ShouldBe(building.Id);
        location.BuildingCode.ShouldBe("B-01");
    }

    private sealed class FakeProjection : IProjectionRepository
    {
        private readonly List<GraphNode> _nodes = [];
        private readonly List<GraphEdge> _edges = [];

        public GraphNode Add(string classification)
        {
            var node = new GraphNode { Id = Guid.NewGuid(), ClassificationIdentifier = classification };
            _nodes.Add(node);
            return node;
        }

        public void Link(Guid dataPoint, Guid target) =>
            _edges.Add(new GraphEdge { SubjectId = dataPoint, PropertyUri = BactwinVocabulary.IsAbout, ObjectId = target });

        public void Relate(Guid subject, string relation, Guid target) =>
            _edges.Add(new GraphEdge { SubjectId = subject, PropertyUri = relation, ObjectId = target });

        public Task<GraphNode?> GetNodeAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_nodes.FirstOrDefault(n => n.Id == id));

        public Task<IReadOnlyList<GraphNode>> GetNodesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GraphNode>>([.. _nodes.Where(n => ids.Contains(n.Id))]);

        public Task<IReadOnlyList<GraphNode>> GetNodesByClassificationAsync(IEnumerable<string> classifications,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GraphNode>>([.. _nodes.Where(n => classifications.Contains(n.ClassificationIdentifier))]);

        public Task<IReadOnlyList<GraphEdge>> GetEdgesAsync(string? propertyUri, Guid? subjectId = null, Guid? objectId = null,
            string? subjectClassification = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GraphEdge>>([.. _edges.Where(e =>
                (propertyUri is null || e.PropertyUri == propertyUri)
                && (subjectId is null || e.SubjectId == subjectId)
                && (objectId is null || e.ObjectId == objectId)
                && (subjectClassification is null
                    || _nodes.Any(n => n.Id == e.SubjectId && n.ClassificationIdentifier == subjectClassification)))]);

        public Task<IReadOnlyList<GraphEdge>> GetIncomingEdgesAsync(IEnumerable<Guid> objectIds, IReadOnlyCollection<string> propertyUris,
            string? subjectClassification = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GraphEdge>>([.. _edges.Where(e => objectIds.Contains(e.ObjectId) && propertyUris.Contains(e.PropertyUri))]);

        public Task<GraphSnapshot> LoadSubgraphAsync(Guid rootId, IReadOnlyCollection<string> downwardRelations, string incomingPropertyUri,
            int maxDepth, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<GraphNode>> SearchElementsAsync(string? query, IReadOnlyCollection<string> excludedClassifications,
            int limit, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<(int Nodes, int Edges)> CountAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<GraphEdge>> GetLinksToArchivedAsync(string propertyUri, string subjectClassification,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeWriter : IGraphWriter
    {
        public List<InboxEvent> Events { get; } = [];

        public Task<string?> SendChangesAsync(Guid useCaseId, IReadOnlyCollection<InboxEvent> events, string? actor = null,
            CancellationToken cancellationToken = default)
        {
            Events.AddRange(events);
            return Task.FromResult<string?>(events.Count == 0 ? null : Guid.NewGuid().ToString());
        }
    }

    private sealed class FakeAudits : IAuditRepository
    {
        public Task AddRangeAsync(IReadOnlyCollection<DataPointAudit> audits, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeSpecs : IOperatorSpecRepository
    {
        public Task<OperatorSpecRecord?> GetAsync(string portfolioKey, CancellationToken cancellationToken = default) =>
            Task.FromResult<OperatorSpecRecord?>(null);

        public Task<IReadOnlyList<OperatorSpecRecord>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<OperatorSpecRecord>>([]);

        public Task SaveAsync(OperatorSpecRecord record, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
