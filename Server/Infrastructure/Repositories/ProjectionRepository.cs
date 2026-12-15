// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.Json;
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.BacTwin.Domain.Models;
using Gaeco.BacTwin.Domain.Repositories;
using Gaeco.Graph.Contracts;
using Gaeco.Graph.Projection;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using GraphRelation = Gaeco.Graph.Projection.Entities.ProjectedRelation;
using GraphRow = Gaeco.Graph.Projection.Entities.ProjectedNode;

namespace Gaeco.BacTwin.Infrastructure.Repositories;

/// <summary>
/// The graph of the use case of the <see cref="GraphScope"/> as the graph projection holds it: active nodes and the relations
/// whose ends are both active. Node ids are GUID strings on the wire; other ids are left out.
/// </summary>
public class ProjectionRepository(IGraphQueries graph, BactwinDbContext db, GraphScope scope) : IProjectionRepository
{
    private Guid UseCaseId => scope.UseCaseId;

    private IQueryable<GraphRow> ActiveNodes
    {
        get
        {
            var useCase = UseCaseId;
            return graph.Nodes.Where(n => n.UseCaseId == useCase && n.Status == NodeStatus.Active);
        }
    }

    public async Task<GraphNode?> GetNodeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var key = id.ToString();
        var row = await ActiveNodes.FirstOrDefaultAsync(n => n.NodeId == key, cancellationToken);
        return row is null ? null : ToNode(row);
    }

    public async Task<IReadOnlyList<GraphNode>> GetNodesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var keys = Keys(ids);
        if (keys.Count == 0)
            return [];
        var rows = await ActiveNodes.Where(n => keys.Contains(n.NodeId)).ToListAsync(cancellationToken);
        return [.. rows.Where(r => Parse(r.NodeId) is not null).Select(ToNode)];
    }

    public async Task<IReadOnlyList<GraphNode>> GetNodesByClassificationAsync(IEnumerable<string> classifications,
        CancellationToken cancellationToken = default)
    {
        var list = classifications.ToList();
        var rows = await ActiveNodes.Where(n => list.Contains(n.Classification)).ToListAsync(cancellationToken);
        return [.. rows.Where(r => Parse(r.NodeId) is not null).Select(ToNode)];
    }

    public async Task<IReadOnlyList<GraphEdge>> GetEdgesAsync(string? propertyUri, Guid? subjectId = null, Guid? objectId = null,
        string? subjectClassification = null, CancellationToken cancellationToken = default)
    {
        var query = OfSubjectClass(Visible(), subjectClassification);
        if (propertyUri is not null)
            query = query.Where(r => r.Predicate == propertyUri);
        if (subjectId is { } subject)
        {
            var key = subject.ToString();
            query = query.Where(r => r.Subject == key);
        }

        if (objectId is { } @object)
        {
            var key = @object.ToString();
            query = query.Where(r => r.Object == key);
        }

        return await EdgesAsync(query, cancellationToken);
    }

    public async Task<GraphSnapshot> LoadSubgraphAsync(Guid rootId, IReadOnlyCollection<string> downwardRelations,
        string incomingPropertyUri, int maxDepth, CancellationToken cancellationToken = default)
    {
        var relations = downwardRelations.ToList();
        var reached = new HashSet<Guid> { rootId };
        var edges = new List<GraphEdge>();
        var frontier = new List<Guid> { rootId };

        for (var depth = 0; depth < maxDepth && frontier.Count > 0; depth++)
        {
            var keys = Keys(frontier);
            var next = await EdgesAsync(Visible().Where(r => keys.Contains(r.Subject) && relations.Contains(r.Predicate)), cancellationToken);
            edges.AddRange(next);
            frontier = [.. next.Select(e => e.ObjectId).Where(reached.Add)];
        }

        var reachedKeys = Keys(reached);
        var incoming = await EdgesAsync(Visible().Where(r => r.Predicate == incomingPropertyUri && reachedKeys.Contains(r.Object)), cancellationToken);
        edges.AddRange(incoming);

        var nodes = await GetNodesAsync(reached.Concat(incoming.Select(e => e.SubjectId)), cancellationToken);
        return new GraphSnapshot(nodes, edges);
    }

    public async Task<IReadOnlyList<GraphEdge>> GetIncomingEdgesAsync(IEnumerable<Guid> objectIds, IReadOnlyCollection<string> propertyUris,
        string? subjectClassification = null, CancellationToken cancellationToken = default)
    {
        var keys = Keys(objectIds);
        var uris = propertyUris.ToList();
        return keys.Count == 0
            ? []
            : await EdgesAsync(OfSubjectClass(Visible(), subjectClassification)
                .Where(r => keys.Contains(r.Object) && uris.Contains(r.Predicate)), cancellationToken);
    }

    /// <summary>
    /// In SQL over the values (<c>jsonb_each_text</c>): name and GlobalId are the first non-empty value, in key
    /// order, of a property whose identifier ends in <c>/Name</c> or <c>/GlobalId</c>. Only nodes with a
    /// GlobalId, ordered by name.
    /// </summary>
    public async Task<IReadOnlyList<GraphNode>> SearchElementsAsync(string? query, IReadOnlyCollection<string> excludedClassifications,
        int limit, CancellationToken cancellationToken = default)
    {
        var table = BactwinDbContext.GraphTablePrefix + "node";
        var pattern = string.IsNullOrWhiteSpace(query) ? null : "%" + EscapeLike(query.Trim()) + "%";
        var sql = $"""
            SELECT n.node_id AS "Value"
            FROM {table} n
            CROSS JOIN LATERAL (
                SELECT v.value AS global_id FROM jsonb_each_text(n.property_values) v
                WHERE lower(v.key) LIKE '%/globalid' AND v.value <> ''
                ORDER BY v.key COLLATE "C" LIMIT 1) g
            LEFT JOIN LATERAL (
                SELECT v.value AS name FROM jsonb_each_text(n.property_values) v
                WHERE lower(v.key) LIKE '%/name' AND v.value <> ''
                ORDER BY v.key COLLATE "C" LIMIT 1) named ON true
            WHERE n.use_case_id = @useCase AND n.status = @active
              AND NOT (n.classification = ANY(@excluded))
              AND (@pattern IS NULL OR named.name ILIKE @pattern OR n.classification ILIKE @pattern OR g.global_id ILIKE @pattern)
            ORDER BY named.name NULLS LAST, n.node_id
            LIMIT @limit
            """;
        var ids = await db.Database.SqlQueryRaw<string>(sql,
                new NpgsqlParameter("useCase", NpgsqlDbType.Uuid) { Value = UseCaseId },
                new NpgsqlParameter("active", NpgsqlDbType.Text) { Value = NodeStatus.Active },
                new NpgsqlParameter("excluded", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = excludedClassifications.ToArray() },
                new NpgsqlParameter("pattern", NpgsqlDbType.Text) { Value = (object?)pattern ?? DBNull.Value },
                new NpgsqlParameter("limit", NpgsqlDbType.Integer) { Value = limit })
            .ToListAsync(cancellationToken);
        var ordered = ids.Select(Parse).OfType<Guid>().ToList();
        var nodes = (await GetNodesAsync(ordered, cancellationToken)).ToDictionary(n => n.Id);
        return [.. ordered.Where(nodes.ContainsKey).Select(id => nodes[id])];
    }

    public async Task<(int Nodes, int Edges)> CountAsync(CancellationToken cancellationToken = default) =>
        (await ActiveNodes.CountAsync(cancellationToken), await Visible().CountAsync(cancellationToken));

    public async Task<IReadOnlyList<GraphEdge>> GetLinksToArchivedAsync(string propertyUri, string subjectClassification,
        CancellationToken cancellationToken = default)
    {
        var useCase = UseCaseId;
        var query = graph.Relations.Where(r => r.UseCaseId == useCase && r.Predicate == propertyUri
            && graph.Nodes.Any(n => n.UseCaseId == useCase && n.NodeId == r.Subject
                                    && n.Classification == subjectClassification && n.Status == NodeStatus.Active)
            && graph.Nodes.Any(n => n.UseCaseId == useCase && n.NodeId == r.Object && n.Status == NodeStatus.Archived));
        return await EdgesAsync(query, cancellationToken);
    }

    private IQueryable<GraphRelation> Visible()
    {
        var useCase = UseCaseId;
        return graph.VisibleRelations.Where(r => r.UseCaseId == useCase);
    }

    private IQueryable<GraphRelation> OfSubjectClass(IQueryable<GraphRelation> relations, string? classification)
    {
        if (classification is null)
            return relations;
        var useCase = UseCaseId;
        return relations.Where(r => graph.Nodes.Any(n => n.UseCaseId == useCase && n.NodeId == r.Subject && n.Classification == classification));
    }

    private static async Task<List<GraphEdge>> EdgesAsync(IQueryable<GraphRelation> query, CancellationToken cancellationToken)
    {
        var rows = await query.Select(r => new { r.Subject, r.Predicate, r.Object }).ToListAsync(cancellationToken);
        return
        [
            .. rows.Select(r => (Subject: Parse(r.Subject), r.Predicate, Object: Parse(r.Object)))
                .Where(r => r.Subject is not null && r.Object is not null)
                .Select(r => new GraphEdge { SubjectId = r.Subject!.Value, PropertyUri = r.Predicate, ObjectId = r.Object!.Value }),
        ];
    }

    private static List<string> Keys(IEnumerable<Guid> ids) => [.. ids.Distinct().Select(id => id.ToString())];

    private static GraphNode ToNode(GraphRow row)
    {
        var properties = Values(row.Values);
        return new GraphNode
        {
            Id = Guid.Parse(row.NodeId),
            ClassificationIdentifier = row.Classification,
            Name = NodeValues.Name(properties),
            IfcGlobalId = NodeValues.IfcGlobalId(properties),
            Properties = properties,
        };
    }

    /// <summary>The values that are set; explicitly empty ones (<c>null</c>) are left out.</summary>
    private static Dictionary<string, string> Values(string json)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(json);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.String)
                values[property.Name] = property.Value.GetString()!;
        }

        return values;
    }

    private static Guid? Parse(string? value) => Guid.TryParse(value, out var id) ? id : null;

    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
