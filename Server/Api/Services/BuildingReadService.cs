// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Domain.Bactwin;
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.BacTwin.Domain.Models;
using Gaeco.BacTwin.Domain.Repositories;

namespace Gaeco.BacTwin.Api.Services;

public sealed record BuildingModelRef(Guid Id, string? Name, string? IfcGlobalId);

public sealed record IfcFileRef(Guid Id, string? Name, string? Trade);

public sealed record BuildingSummary(
    Guid Id,
    string? Name,
    string? BuildingCode,
    string ClassificationIdentifier,
    string Classification,
    bool HasModel,
    IReadOnlyList<BuildingModelRef> IfcBuildings,
    IReadOnlyList<IfcFileRef> IfcFiles);

public sealed record ElementHit(
    Guid Id,
    string? Name,
    string ClassificationIdentifier,
    string Classification,
    string? IfcGlobalId,
    int DataPointCount,
    Guid? StoreyId,
    string? StoreyName,
    Guid? SpaceId,
    string? SpaceName);

/// <summary>A data point of a building with the place it is linked to.</summary>
public sealed record BuildingDataPoint(
    Guid NodeId,
    string? Bas,
    string? ObjectType,
    string? DeviceInstance,
    string? ObjectInstance,
    string? Description,
    Guid TargetId,
    string? TargetName,
    string TargetClassification,
    string? StoreyName,
    string? SpaceName);

/// <summary>Buildings, trees and element search from the projection.</summary>
/// <summary>
/// Buildings, their structure and their data points from the graph. The IFC files of a building are the
/// file references (<c>mont#IfcFileResource</c>) about the IfcProjects above its IfcBuildings, if the use case
/// may read them.
/// </summary>
public class BuildingReadService(IProjectionRepository projection, GraphVocabulary vocabulary)
{
    private const int MaxDepth = 8;

    public async Task<IReadOnlyList<BuildingSummary>> GetBuildingsAsync(CancellationToken cancellationToken)
    {
        var buildings = await projection.GetNodesByClassificationAsync(vocabulary.BuildingClasses, cancellationToken);
        var structure = await projection.GetNodesByClassificationAsync(
            [vocabulary.IfcProjectClass, vocabulary.IfcSiteClass, vocabulary.IfcBuildingClass], cancellationToken);

        var edges = new List<GraphEdge>();
        foreach (var relation in vocabulary.BuildingToModelRelations)
            edges.AddRange(await projection.GetEdgesAsync(relation, cancellationToken: cancellationToken));
        var structureIds = structure.Select(n => n.Id).ToHashSet();
        edges.AddRange((await projection.GetEdgesAsync(vocabulary.AggregatesRelation, cancellationToken: cancellationToken))
            .Where(e => structureIds.Contains(e.SubjectId)));

        var graph = new GraphSnapshot(buildings.Concat(structure), edges);

        // File reference -isAbout-> IfcProject -aggregates-> IfcSite -aggregates-> IfcBuilding <-BuildingHasIfcBuilding- building.
        var fileLinks = await projection.GetEdgesAsync(BactwinVocabulary.IsAbout, subjectClassification: vocabulary.IfcFileClass, cancellationToken: cancellationToken);
        var fileNodes = (await projection.GetNodesAsync(fileLinks.Select(e => e.SubjectId), cancellationToken)).ToDictionary(n => n.Id);
        var filesOfRoot = fileLinks.Where(e => fileNodes.ContainsKey(e.SubjectId)).ToLookup(e => e.ObjectId, e => fileNodes[e.SubjectId]);
        var modelRelations = vocabulary.BuildingToModelRelations.ToHashSet(StringComparer.Ordinal);
        var parentsOf = graph.Edges.Where(e => e.PropertyUri == vocabulary.AggregatesRelation).ToLookup(e => e.ObjectId, e => e.SubjectId);
        IEnumerable<GraphNode> FilesOf(Guid building)
        {
            var seen = new HashSet<Guid>();
            List<Guid> level = [.. graph.Edges.Where(e => e.SubjectId == building && modelRelations.Contains(e.PropertyUri)).Select(e => e.ObjectId)];
            for (var depth = 0; depth < MaxDepth && level.Count > 0; depth++)
                level = [.. level.Where(seen.Add).SelectMany(id => parentsOf[id])];
            return seen.SelectMany(id => filesOfRoot[id]).DistinctBy(f => f.Id);
        }

        var result = new List<BuildingSummary>();
        var covered = new HashSet<Guid>();

        foreach (var building in buildings)
        {
            var models = BuildingTreeBuilder.FindIfcBuildings(graph, building, vocabulary);
            covered.UnionWith(models.Select(m => m.Id));
            result.Add(Summary(building, models, FilesOf(building.Id)));
        }

        // IFC buildings no portfolio building points at (yet): listed on their own.
        foreach (var ifcBuilding in structure.Where(n => n.ClassificationIdentifier == vocabulary.IfcBuildingClass && !covered.Contains(n.Id)))
            result.Add(Summary(ifcBuilding, [ifcBuilding], []));

        return [.. result
            .OrderByDescending(b => b.HasModel)
            .ThenBy(b => b.Name, NaturalComparer.Instance)];
    }

    private BuildingSummary Summary(GraphNode node, IReadOnlyList<GraphNode> models, IEnumerable<GraphNode> files) =>
        new(node.Id, node.Name ?? models.FirstOrDefault()?.Name, node.Properties.GetValueOrDefault(vocabulary.BuildingCodeProperty),
            node.ClassificationIdentifier, NodeValues.LocalName(node.ClassificationIdentifier), models.Count > 0,
            [.. models.Select(m => new BuildingModelRef(m.Id, m.Name, m.IfcGlobalId))],
            [.. files.Select(f => new IfcFileRef(f.Id,
                f.Properties.GetValueOrDefault(vocabulary.IfcFileNameProperty) ?? f.Name,
                f.Properties.GetValueOrDefault(vocabulary.IfcFileTradeProperty)))]);

    public async Task<BuildingTree?> GetTreeAsync(Guid buildingId, CancellationToken cancellationToken)
    {
        var graph = await projection.LoadSubgraphAsync(buildingId, BuildingTreeBuilder.DownwardRelations(vocabulary),
            BactwinVocabulary.IsAbout, MaxDepth, cancellationToken);
        return BuildingTreeBuilder.Build(graph, buildingId, vocabulary);
    }

    public async Task<IReadOnlyList<ElementHit>?> SearchAsync(Guid? buildingId, string? query, int limit, CancellationToken cancellationToken)
    {
        if (buildingId is { } id)
        {
            var tree = await GetTreeAsync(id, cancellationToken);
            if (tree is null)
                return null;

            return [.. tree.AllElements()
                .Where(x => Matches(x.Element, query))
                .Take(limit)
                .Select(x => new ElementHit(x.Element.Id, x.Element.Name, x.Element.ClassificationIdentifier,
                    x.Element.Classification, x.Element.IfcGlobalId, x.Element.DataPointIds.Count,
                    x.Storey.Id, x.Storey.Name, x.Space?.Id, x.Space?.Name))];
        }

        var excluded = vocabulary.SpatialClasses.Concat(vocabulary.NonElementClasses).Append(BactwinVocabulary.DataPoint).ToList();
        var nodes = await projection.SearchElementsAsync(query, excluded, limit, cancellationToken);
        var links = (await projection.GetIncomingEdgesAsync(nodes.Select(n => n.Id), [BactwinVocabulary.IsAbout], BactwinVocabulary.DataPoint, cancellationToken))
            .GroupBy(e => e.ObjectId).ToDictionary(g => g.Key, g => g.Count());

        return [.. nodes.Select(n => new ElementHit(n.Id, n.Name, n.ClassificationIdentifier,
            NodeValues.LocalName(n.ClassificationIdentifier), n.IfcGlobalId, links.GetValueOrDefault(n.Id), null, null, null, null))];
    }

    private static bool Matches(TreeElement element, string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return true;
        var q = query.Trim();
        return (element.Name?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
               || element.Classification.Contains(q, StringComparison.OrdinalIgnoreCase)
               || (element.IfcGlobalId?.Contains(q, StringComparison.Ordinal) ?? false);
    }

    /// <summary>Every data point of the building, at whatever level it hangs.</summary>
    public async Task<IReadOnlyList<BuildingDataPoint>?> GetBuildingDataPointsAsync(Guid buildingId, CancellationToken cancellationToken)
    {
        var tree = await GetTreeAsync(buildingId, cancellationToken);
        if (tree is null)
            return null;

        var places = new List<(Guid Id, string? Name, string Classification, string? Storey, string? Space, IReadOnlyList<Guid> DataPoints)>
        {
            (tree.Id, tree.Name, tree.ClassificationIdentifier, null, null, tree.DataPointIds),
        };
        places.AddRange(tree.IfcBuildings.Select(b => (b.Id, b.Name, vocabulary.IfcBuildingClass, (string?)null, (string?)null, b.DataPointIds)));
        foreach (var storey in tree.Storeys)
        {
            places.Add((storey.Id, storey.Name, vocabulary.StoreyClass, storey.Name, null, storey.DataPointIds));
            places.AddRange(storey.Spaces.Select(sp => (sp.Id, sp.Name, vocabulary.SpaceClass, storey.Name, sp.Name, sp.DataPointIds)));
        }
        places.AddRange(tree.AllElements().Select(x => (x.Element.Id, x.Element.Name, x.Element.ClassificationIdentifier,
            x.Storey.Name, x.Space?.Name, x.Element.DataPointIds)));

        var linked = places.Where(p => p.DataPoints.Count > 0).ToList();
        var nodes = (await projection.GetNodesAsync(linked.SelectMany(p => p.DataPoints), cancellationToken)).ToDictionary(n => n.Id);

        return [.. linked
            .SelectMany(p => p.DataPoints.Select(dp => (Place: p, Node: nodes.GetValueOrDefault(dp), Id: dp)))
            .Select(x => new BuildingDataPoint(x.Id,
                x.Node?.Properties.GetValueOrDefault(BactwinVocabulary.Bas),
                x.Node?.Properties.GetValueOrDefault(BactwinVocabulary.ObjectType),
                x.Node?.Properties.GetValueOrDefault(BactwinVocabulary.DeviceInstance),
                x.Node?.Properties.GetValueOrDefault(BactwinVocabulary.ObjectInstance),
                x.Node?.Properties.GetValueOrDefault(BactwinVocabulary.Description),
                x.Place.Id, x.Place.Name, NodeValues.LocalName(x.Place.Classification), x.Place.Storey, x.Place.Space))
            .OrderBy(d => d.Bas, StringComparer.Ordinal)];
    }
}
