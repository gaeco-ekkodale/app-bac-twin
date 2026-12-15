// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Domain.Graph;
using Gaeco.BacTwin.Domain.Models;

namespace Gaeco.BacTwin.Domain.Repositories;

/// <summary>
/// Read access to the graph of the use case of the <see cref="Graph.GraphScope"/> (the graph projection): active nodes and the
/// relations whose ends are both active.
/// </summary>
public interface IProjectionRepository
{
    Task<GraphNode?> GetNodeAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<GraphNode>> GetNodesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<GraphNode>> GetNodesByClassificationAsync(IEnumerable<string> classifications,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Edges with the given property, filtered by subject and/or object when given, and by the
    /// classification of the subject node: <c>mont:isAbout</c> is shared by BACtwin data points and
    /// AASX shells, so every BACtwin query of it names <c>mont:BACtwinDataPoint</c>.
    /// </summary>
    Task<IReadOnlyList<GraphEdge>> GetEdgesAsync(string? propertyUri, Guid? subjectId = null, Guid? objectId = null,
        string? subjectClassification = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the part of the graph reachable from <paramref name="rootId"/> along the given relations
    /// (subject to object), plus the edges with <paramref name="incomingPropertyUri"/> pointing at any
    /// reached node and the nodes at their subject end.
    /// </summary>
    Task<GraphSnapshot> LoadSubgraphAsync(Guid rootId, IReadOnlyCollection<string> downwardRelations,
        string incomingPropertyUri, int maxDepth, CancellationToken cancellationToken = default);

    /// <summary>Edges with the given property that point at the given objects.</summary>
    Task<IReadOnlyList<GraphEdge>> GetIncomingEdgesAsync(IEnumerable<Guid> objectIds, IReadOnlyCollection<string> propertyUris,
        string? subjectClassification = null, CancellationToken cancellationToken = default);

    /// <summary>Case-insensitive search over name, classification and GlobalId of nodes that have a GlobalId.</summary>
    Task<IReadOnlyList<GraphNode>> SearchElementsAsync(string? query, IReadOnlyCollection<string> excludedClassifications,
        int limit, CancellationToken cancellationToken = default);

    Task<(int Nodes, int Edges)> CountAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The relations <paramref name="propertyUri"/> from active nodes of <paramref name="subjectClassification"/>
    /// to archived nodes: links whose place no longer exists. Relations of an archived end are not visible,
    /// so they come from all relations of the projection.
    /// </summary>
    Task<IReadOnlyList<GraphEdge>> GetLinksToArchivedAsync(string propertyUri, string subjectClassification,
        CancellationToken cancellationToken = default);
}

public interface IAuditRepository
{
    Task AddRangeAsync(IReadOnlyCollection<DataPointAudit> audits, CancellationToken cancellationToken = default);
}

public interface IImportRepository
{
    Task AddAsync(DataPointImport import, CancellationToken cancellationToken = default);

    /// <summary>Imports into the use case (of a building; null: all), newest first, with their items.</summary>
    Task<IReadOnlyList<DataPointImport>> GetAllAsync(Guid useCaseId, Guid? buildingId, CancellationToken cancellationToken = default);

    Task<DataPointImport?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task MarkRevokedAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken = default);
}

public interface IOperatorSpecRepository
{
    Task<OperatorSpecRecord?> GetAsync(string portfolioKey, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OperatorSpecRecord>> GetAllAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(OperatorSpecRecord record, CancellationToken cancellationToken = default);
}
