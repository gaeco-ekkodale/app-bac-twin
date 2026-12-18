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

/// <summary>
/// Walks from a building object up to its portfolio (like gaeco-mcp <c>mcp_ancestors</c>):
/// element -containsElement- storey/space -aggregates- storey -aggregates- IfcBuilding
/// -BuildingHasIfcBuilding- IBPDI building -portfolioHasBuilding- portfolio.
/// </summary>
public class LocationService(IProjectionRepository projection, GraphVocabulary vocabulary)
{
    private const int MaxSteps = 12;

    public async Task<LocationChain?> GetChainAsync(Guid nodeId, CancellationToken cancellationToken)
    {
        var target = await projection.GetNodeAsync(nodeId, cancellationToken);
        if (target is null)
            return null;

        IReadOnlyCollection<string> upward =
        [
            vocabulary.ContainsElementRelation,
            vocabulary.AggregatesRelation,
            vocabulary.PortfolioHasBuildingRelation,
            .. vocabulary.BuildingToModelRelations,
        ];

        var chain = new LocationChain { Target = Node(target) };
        chain = Assign(chain, target);

        var current = target;
        var visited = new HashSet<Guid> { target.Id };
        for (var step = 0; step < MaxSteps; step++)
        {
            var parents = await projection.GetIncomingEdgesAsync([current.Id], upward, cancellationToken: cancellationToken);
            // Spatial containment first: an element contained in a space is also listed at its storey.
            // At an IfcBuilding the portfolio building comes before the IfcSite: above the site there
            // is only the IfcProject.
            var edge = parents
                .OrderBy(e => Rank(e.PropertyUri))
                .FirstOrDefault(e => !visited.Contains(e.SubjectId));
            if (edge is null)
                break;

            var parent = await projection.GetNodeAsync(edge.SubjectId, cancellationToken);
            if (parent is null)
                break;
            visited.Add(parent.Id);
            chain = Assign(chain, parent);
            current = parent;
        }

        // A storey that contains the element directly, while a space of that storey is not known: fine.
        return chain;
    }

    private int Rank(string relation) =>
        relation == vocabulary.ContainsElementRelation ? 0
        : vocabulary.BuildingToModelRelations.Contains(relation) ? 1
        : relation == vocabulary.AggregatesRelation ? 2
        : 3;

    private LocationChain Assign(LocationChain chain, GraphNode node)
    {
        var c = node.ClassificationIdentifier;
        if (c == vocabulary.PortfolioClass)
            return chain with { Portfolio = chain.Portfolio ?? Node(node), PortfolioName = chain.PortfolioName ?? node.Name };
        if (vocabulary.IsBuilding(c))
            return chain with
            {
                Building = chain.Building ?? Node(node),
                BuildingCode = chain.BuildingCode ?? node.Properties.GetValueOrDefault(vocabulary.BuildingCodeProperty),
            };
        if (c == vocabulary.IfcBuildingClass)
            return chain with { IfcBuilding = chain.IfcBuilding ?? Node(node) };
        if (c == vocabulary.StoreyClass)
            return chain with { Storey = chain.Storey ?? Node(node) };
        if (c == vocabulary.SpaceClass)
            return chain with { Space = chain.Space ?? Node(node) };
        if (c == vocabulary.IfcProjectClass || c == vocabulary.IfcSiteClass || c == BactwinVocabulary.DataPoint)
            return chain;
        return chain with { Element = chain.Element ?? Node(node) };
    }

    private static LocationNode Node(GraphNode node) =>
        new(node.Id, node.ClassificationIdentifier, NodeValues.LocalName(node.ClassificationIdentifier), node.Name);
}
