// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Domain.Models;
using Gaeco.Graph.Contracts;

namespace Gaeco.BacTwin.Domain.Bactwin;

public enum SaveStatus
{
    /// <summary>A new data point node and its link.</summary>
    Created,

    /// <summary>Values of the existing node changed.</summary>
    Updated,

    /// <summary>The BAS changed: new node (new UUIDv5), old node removed (decision 2026-10-28, UC-6 A2).</summary>
    Replaced,

    /// <summary>Nothing differs from the graph: no event.</summary>
    Unchanged,
}

/// <summary>What the save knows before deciding.</summary>
/// <param name="UseCaseId">The use case the change is written through.</param>
/// <param name="TargetId">The building object the data point is about.</param>
/// <param name="NodeId">UUIDv5 over the new BAS.</param>
/// <param name="Desired">All values the node should carry.</param>
/// <param name="Existing">Values of the node <paramref name="NodeId"/> in the projection; null if unknown.</param>
/// <param name="LinkExists">Whether <c>NodeId -isAbout-&gt; TargetId</c> is in the projection.</param>
/// <param name="EditedNodeId">The node that was edited, when it differs from <paramref name="NodeId"/> (BAS changed).</param>
/// <param name="EditedNodeEdges">The isAbout edges of the edited node.</param>
public sealed record SaveInput(
    Guid UseCaseId,
    Guid TargetId,
    Guid NodeId,
    IReadOnlyDictionary<string, string?> Desired,
    IReadOnlyDictionary<string, string>? Existing,
    bool LinkExists,
    Guid? EditedNodeId,
    IReadOnlyCollection<GraphEdge> EditedNodeEdges);

public sealed record SavePlan(SaveStatus Status, Guid NodeId, IReadOnlyList<InboxEvent> Events);

/// <summary>
/// Turns a checked form into inbox events: <c>NodeUpserted</c> with the changed values only (null:
/// the field is empty), then <c>RelationUpserted</c> <c>mont:isAbout</c> if the link is missing. When
/// the BAS changed, the old node and its links are withdrawn in the same batch. Only the data point
/// node is ever written; the building object at the other end of the link is not touched (BR-06).
/// </summary>
public static class DataPointPlanner
{
    public static SavePlan Plan(SaveInput input)
    {
        var events = new List<InboxEvent>();
        var changes = Changes(input.Desired, input.Existing);
        var nodeIsNew = input.Existing is null;

        if (nodeIsNew || changes.Count > 0)
            events.Add(new NodeUpserted
            {
                UseCaseId = input.UseCaseId,
                NodeId = input.NodeId.ToString(),
                Classification = BactwinVocabulary.DataPoint,
                Values = nodeIsNew ? Present(input.Desired) : changes,
            });
        if (!input.LinkExists)
            events.Add(LinkEvents.Upserted(input.UseCaseId, input.NodeId, input.TargetId));

        var replaced = input.EditedNodeId is { } old && old != input.NodeId;
        if (replaced)
        {
            foreach (var edge in input.EditedNodeEdges.Where(e => e.PropertyUri == BactwinVocabulary.IsAbout))
                events.Add(LinkEvents.Deleted(input.UseCaseId, edge.SubjectId, edge.ObjectId));
            events.Add(new NodeDeleted { UseCaseId = input.UseCaseId, NodeId = input.EditedNodeId!.Value.ToString() });
        }

        var status = replaced ? SaveStatus.Replaced
            : nodeIsNew ? SaveStatus.Created
            : events.Count > 0 ? SaveStatus.Updated
            : SaveStatus.Unchanged;
        return new SavePlan(status, input.NodeId, events);
    }

    /// <summary>Only the values that differ from the node; a value that was cleared is sent as null (empty).</summary>
    public static Dictionary<string, string?> Changes(IReadOnlyDictionary<string, string?> desired, IReadOnlyDictionary<string, string>? existing)
    {
        var changes = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, value) in desired)
        {
            var current = existing?.GetValueOrDefault(key);
            if (string.IsNullOrEmpty(value))
            {
                if (!string.IsNullOrEmpty(current))
                    changes[key] = null;
                continue;
            }

            if (!string.Equals(current, value, StringComparison.Ordinal))
                changes[key] = value;
        }

        return changes;
    }

    private static Dictionary<string, string?> Present(IReadOnlyDictionary<string, string?> desired) =>
        desired.Where(p => !string.IsNullOrEmpty(p.Value)).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
}

/// <summary>
/// What to send when a building object is archived or a user removes a data point: <c>RelationDeleted</c>
/// for every isAbout edge of the data points concerned, then <c>NodeDeleted</c> for each data point left
/// without a link (a data point only exists as the link to its place). Both withdraw BACtwin's own
/// statement; a node no source knows any more is archived by the event router.
/// </summary>
public static class LinkRemovalPlanner
{
    /// <param name="useCaseId">The use case the change is written through.</param>
    /// <param name="targetId">The building object that is gone, or whose data point is removed.</param>
    /// <param name="isAboutEdges">Every isAbout edge of the data points concerned (to this object and to others).</param>
    public static IReadOnlyList<InboxEvent> Plan(Guid useCaseId, Guid targetId, IReadOnlyCollection<GraphEdge> isAboutEdges)
    {
        var dataPoints = isAboutEdges
            .Where(e => e.ObjectId == targetId && e.PropertyUri == BactwinVocabulary.IsAbout)
            .Select(e => e.SubjectId)
            .Distinct()
            .ToList();

        var events = dataPoints
            .Select(dp => (InboxEvent)LinkEvents.Deleted(useCaseId, dp, targetId))
            .ToList();

        foreach (var dp in dataPoints)
        {
            var remaining = isAboutEdges.Any(e => e.SubjectId == dp && e.ObjectId != targetId
                                                  && e.PropertyUri == BactwinVocabulary.IsAbout);
            if (!remaining)
                events.Add(new NodeDeleted { UseCaseId = useCaseId, NodeId = dp.ToString() });
        }

        return events;
    }
}

/// <summary>The <c>mont:isAbout</c> link of a data point to its place.</summary>
public static class LinkEvents
{
    public static RelationUpserted Upserted(Guid useCaseId, Guid dataPoint, Guid target) => new()
    {
        UseCaseId = useCaseId,
        Subject = dataPoint.ToString(),
        Predicate = BactwinVocabulary.IsAbout,
        Object = target.ToString(),
    };

    public static RelationDeleted Deleted(Guid useCaseId, Guid dataPoint, Guid target) => new()
    {
        UseCaseId = useCaseId,
        Subject = dataPoint.ToString(),
        Predicate = BactwinVocabulary.IsAbout,
        Object = target.ToString(),
    };
}
