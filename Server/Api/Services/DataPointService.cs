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
using Gaeco.BacTwin.Api.Options;
using Gaeco.BacTwin.Domain.Bactwin;
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.BacTwin.Domain.Models;
using Gaeco.BacTwin.Domain.Repositories;
using Gaeco.Graph.Contracts;

namespace Gaeco.BacTwin.Api.Services;

/// <summary>A data point as the form shows it.</summary>
public sealed record DataPointView(
    Guid NodeId,
    string? Bas,
    string? OrtsBas,
    DataPointInput Input,
    IReadOnlyList<Guid> TargetIds,
    string? Version);

/// <summary>Everything the form needs to offer a (new or existing) data point at a building object.</summary>
public sealed record DataPointContext(
    LocationChain Location,
    OperatorSpecification Specification,
    IReadOnlyList<OrtsSuggestion> OrtsSuggestions,
    IReadOnlyList<DataPointView> DataPoints);

/// <summary>Who acts: the name for the audit, the Keycloak <c>sub</c> as <c>Actor</c> of the graph events.</summary>
public sealed record Actor(string? Name, string? Subject);

/// <param name="BatchId">The change batch sent, null when nothing was sent; applied once <c>GET /api/batches/{id}</c> finds it.</param>
public sealed record SaveResult(
    string Status,
    Guid NodeId,
    Guid? PreviousNodeId,
    string Bas,
    int EventCount,
    IReadOnlyList<Issue> Warnings,
    string? BatchId);

public sealed record RemoveResult(string Status, Guid NodeId, bool NodeDeleted, int EventCount, string? BatchId);

/// <summary>One row of <see cref="DataPointService.SaveManyAsync"/>; <c>Key</c> identifies it in the result.</summary>
public sealed record SaveRow(int Key, Guid TargetId, DataPointInput Input, Guid? EditedNodeId);

public sealed record SaveManyResult(
    IReadOnlyDictionary<int, SaveResult> Saved,
    IReadOnlyDictionary<int, DataPointException> Failed,
    string? BatchId);

/// <summary>A checked save, planned but not sent.</summary>
public sealed record PlannedSave(Guid TargetId, Guid? EditedNodeId, string Bas, SavePlan Plan, IReadOnlyList<Issue> Warnings);

public sealed class DataPointException(int statusCode, string message, IReadOnlyList<Issue>? issues = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    public IReadOnlyList<Issue> Issues { get; } = issues ?? [];
}

/// <summary>
/// Create, edit and remove BACtwin data points (PBIs 9830-9832): form context with the Orts-BAS
/// proposal, the checks of UC-6 2.10, and one change batch per action into the app's inbox.
/// </summary>
public class DataPointService(
    IProjectionRepository projection,
    IAuditRepository audits,
    IGraphWriter writer,
    LocationService locations,
    OperatorSpecService specs,
    GraphVocabulary vocabulary,
    GraphScope scope,
    TimeProvider clock,
    ILogger<DataPointService> logger)
{
    private static BactwinCatalog Catalog => BactwinCatalog.Default;

    public async Task<DataPointContext> GetContextAsync(Guid targetId, CancellationToken cancellationToken)
    {
        var (location, spec) = await ResolveTargetAsync(targetId, cancellationToken);
        var points = await DataPointsAtAsync(targetId, spec, cancellationToken);
        return new DataPointContext(location, spec, OrtsBasSuggester.Suggest(location, spec), points);
    }

    public async Task<DataPointView?> GetAsync(Guid nodeId, CancellationToken cancellationToken)
    {
        var node = await projection.GetNodeAsync(nodeId, cancellationToken);
        if (node is null || node.ClassificationIdentifier != BactwinVocabulary.DataPoint)
            return null;
        var targets = (await projection.GetEdgesAsync(BactwinVocabulary.IsAbout, subjectId: nodeId, subjectClassification: BactwinVocabulary.DataPoint, cancellationToken: cancellationToken))
            .Select(e => e.ObjectId).ToList();
        var location = targets.Count > 0 ? await locations.GetChainAsync(targets[0], cancellationToken) : null;
        var spec = await specs.ForPortfolioAsync(location?.PortfolioKey ?? OperatorSpecification.DefaultKey, cancellationToken);
        return View(node, spec, targets);
    }

    public async Task<ValidationResult> ValidateAsync(Guid targetId, DataPointInput input, Guid? editedNodeId, CancellationToken cancellationToken)
    {
        var (location, spec) = await ResolveTargetAsync(targetId, cancellationToken);
        return await ValidateAsync(input, editedNodeId, location, spec, cancellationToken);
    }

    public async Task<SaveResult> SaveAsync(Guid targetId, DataPointInput raw, Guid? editedNodeId, Actor actor, CancellationToken cancellationToken)
    {
        var planned = await PlanSaveAsync(targetId, raw, editedNodeId, new SaveCache(), cancellationToken);
        var batchId = await writer.SendChangesAsync(scope.UseCaseId, planned.Plan.Events, actor.Subject, cancellationToken);
        await audits.AddRangeAsync([Audit(planned, actor)], cancellationToken);

        logger.LogInformation("Data point {Bas} at {Target}: {Status}, {Count} event(s) in batch {Batch}, {Warnings} warning(s).",
            planned.Bas, targetId, Status(planned.Plan), planned.Plan.Events.Count, batchId, planned.Warnings.Count);
        return Result(planned, batchId);
    }

    /// <summary>
    /// Saves many data points as one change batch (the mass import). A row that fails its check is reported
    /// in <c>Failed</c> and left out; nothing is sent when no row has a change.
    /// </summary>
    public async Task<SaveManyResult> SaveManyAsync(IReadOnlyList<SaveRow> rows, Actor actor, CancellationToken cancellationToken)
    {
        var planned = new Dictionary<int, PlannedSave>();
        var failed = new Dictionary<int, DataPointException>();
        // The places and the data points of the use case are read once for all rows, not once per row.
        var cache = new SaveCache();
        foreach (var row in rows)
        {
            try
            {
                planned[row.Key] = await PlanSaveAsync(row.TargetId, row.Input, row.EditedNodeId, cache, cancellationToken);
            }
            catch (DataPointException ex)
            {
                failed[row.Key] = ex;
            }
        }

        var batchId = await writer.SendChangesAsync(scope.UseCaseId, [.. planned.Values.SelectMany(p => p.Plan.Events)], actor.Subject, cancellationToken);
        await audits.AddRangeAsync([.. planned.Values.Select(p => Audit(p, actor))], cancellationToken);
        logger.LogInformation("{Count} data point(s) saved in batch {Batch}, {Failed} failed.", planned.Count, batchId, failed.Count);
        return new SaveManyResult(planned.ToDictionary(p => p.Key, p => Result(p.Value, batchId)), failed, batchId);
    }

    /// <summary>What the rows of one save share: the resolved places and the data points of the use case.</summary>
    private sealed class SaveCache
    {
        public Dictionary<Guid, (LocationChain Location, OperatorSpecification Spec)> Targets { get; } = [];

        public IReadOnlyCollection<(Guid Id, IReadOnlyDictionary<string, string> Properties)>? DataPoints { get; set; }
    }

    /// <summary>
    /// Checks the form and plans the events; throws <see cref="DataPointException"/> (422) when a check fails, and
    /// (404) when the edited node that a changed BAS replaces is not a data point.
    /// </summary>
    private async Task<PlannedSave> PlanSaveAsync(Guid targetId, DataPointInput raw, Guid? editedNodeId, SaveCache cache,
        CancellationToken cancellationToken)
    {
        if (!cache.Targets.TryGetValue(targetId, out var target))
            cache.Targets[targetId] = target = await ResolveTargetAsync(targetId, cancellationToken);
        var (location, spec) = target;
        var input = raw.Normalized();
        cache.DataPoints ??= await DataPointValuesAsync(cancellationToken);
        var check = Validate(input, editedNodeId, location, spec, cache.DataPoints);
        if (check.HasErrors)
            throw new DataPointException(422, "Der Datenpunkt ist nicht konsistent.", check.Issues);

        var nodeId = check.NodeId;
        // A changed BAS deletes the edited node: only ever a data point, never the place or another node (BR-06).
        if (editedNodeId is { } replaced && replaced != nodeId
            && (await projection.GetNodeAsync(replaced, cancellationToken))?.ClassificationIdentifier != BactwinVocabulary.DataPoint)
            throw new DataPointException(404, $"Der bearbeitete Datenpunkt {replaced} ist nicht bekannt.");

        var existing = await projection.GetNodeAsync(nodeId, cancellationToken);
        var link = await projection.GetEdgesAsync(BactwinVocabulary.IsAbout, subjectId: nodeId, objectId: targetId, subjectClassification: BactwinVocabulary.DataPoint, cancellationToken: cancellationToken);
        var editedEdges = editedNodeId is { } edited && edited != nodeId
            ? await projection.GetEdgesAsync(BactwinVocabulary.IsAbout, subjectId: edited, subjectClassification: BactwinVocabulary.DataPoint, cancellationToken: cancellationToken)
            : [];

        var plan = DataPointPlanner.Plan(new SaveInput(
            scope.UseCaseId,
            targetId,
            nodeId,
            input.ToProperties(check.Bas.OrtsBas, check.Bas.Bas, Catalog.Version),
            existing?.Properties,
            link.Count > 0,
            editedNodeId,
            editedEdges));

        return new PlannedSave(targetId, editedNodeId, check.Bas.Bas, plan,
            [.. check.Issues.Where(i => i.Severity == IssueSeverity.Warning)]);
    }

    /// <summary>Removes the data point from the building object; without another link the node goes too.</summary>
    public async Task<RemoveResult> RemoveAsync(Guid targetId, Guid nodeId, Actor actor, CancellationToken cancellationToken)
    {
        var results = await RemoveManyAsync([(targetId, nodeId)], actor, cancellationToken);
        return results.Count == 1 ? results[0] : throw new DataPointException(404, $"Datenpunkt {nodeId} ist nicht mit {targetId} verknüpft.");
    }

    /// <summary>
    /// Removes data points from their building objects as one change batch (taking an import back); pairs
    /// whose link is not in the graph are left out of the result.
    /// </summary>
    public async Task<IReadOnlyList<RemoveResult>> RemoveManyAsync(IReadOnlyList<(Guid TargetId, Guid NodeId)> links, Actor actor,
        CancellationToken cancellationToken)
    {
        var planned = new List<(Guid TargetId, Guid NodeId, string Bas, IReadOnlyList<InboxEvent> Events)>();
        foreach (var (targetId, nodeId) in links.Distinct())
        {
            var edges = await projection.GetEdgesAsync(BactwinVocabulary.IsAbout, subjectId: nodeId, subjectClassification: BactwinVocabulary.DataPoint, cancellationToken: cancellationToken);
            if (!edges.Any(e => e.ObjectId == targetId))
                continue;
            var node = await projection.GetNodeAsync(nodeId, cancellationToken);
            planned.Add((targetId, nodeId, node?.Properties.GetValueOrDefault(BactwinVocabulary.Bas) ?? string.Empty,
                LinkRemovalPlanner.Plan(scope.UseCaseId, targetId, edges)));
        }

        var batchId = await writer.SendChangesAsync(scope.UseCaseId, [.. planned.SelectMany(p => p.Events)], actor.Subject, cancellationToken);
        var now = clock.GetUtcNow();
        await audits.AddRangeAsync([.. planned.Select(p => new DataPointAudit
        {
            TargetId = p.TargetId,
            NodeId = p.NodeId,
            Bas = p.Bas,
            Status = "removed",
            EventCount = p.Events.Count,
            Actor = actor.Name,
            CreatedAt = now,
        })], cancellationToken);

        return [.. planned.Select(p => new RemoveResult("removed", p.NodeId, p.Events.OfType<NodeDeleted>().Any(), p.Events.Count, batchId))];
    }

    /// <summary>The selected object, if it is a valid end of mont:isAbout, with its chain and specification.</summary>
    public async Task<(LocationChain Location, OperatorSpecification Spec)> ResolveTargetAsync(Guid targetId, CancellationToken cancellationToken)
    {
        var location = await locations.GetChainAsync(targetId, cancellationToken)
                       ?? throw new DataPointException(404, $"{targetId} ist im Use Case {scope.UseCaseId} nicht bekannt.");

        var classification = location.Target.ClassificationIdentifier;
        if (vocabulary.IsBuilding(classification))
            throw new DataPointException(422, "Datenpunkte hängen am IFC-Gebäude, nicht am Portfolio-Gebäude: bitte das IFC-Gebäude wählen.");
        if (classification == BactwinVocabulary.DataPoint
            || classification == vocabulary.IfcProjectClass || classification == vocabulary.IfcSiteClass
            || vocabulary.NonElementClasses.Contains(classification)
            || !classification.StartsWith("https://identifier.buildingsmart.org/uri/buildingsmart/ifc/", StringComparison.Ordinal))
            throw new DataPointException(422, $"{location.Target.Classification} kann keinen Datenpunkt tragen (Gebäude, Geschoss, Raum oder Bauteil wählen).");

        var spec = await specs.ForPortfolioAsync(location.PortfolioKey, cancellationToken);
        return (location, spec);
    }

    private async Task<ValidationResult> ValidateAsync(DataPointInput input, Guid? editedNodeId, LocationChain location,
        OperatorSpecification spec, CancellationToken cancellationToken) =>
        Validate(input, editedNodeId, location, spec, await DataPointValuesAsync(cancellationToken));

    private static ValidationResult Validate(DataPointInput input, Guid? editedNodeId, LocationChain location, OperatorSpecification spec,
        IReadOnlyCollection<(Guid Id, IReadOnlyDictionary<string, string> Properties)> others)
    {
        var bas = BasCodec.Compose(input.Normalized(), spec, Catalog);
        var context = new ValidationContext(BactwinVocabulary.NodeId(bas.Bas), editedNodeId, others, location);
        return DataPointValidator.Validate(input, spec, Catalog, context);
    }

    /// <summary>The values of every data point of the use case (uniqueness of BAS and BACnet address).</summary>
    private async Task<IReadOnlyCollection<(Guid Id, IReadOnlyDictionary<string, string> Properties)>> DataPointValuesAsync(
        CancellationToken cancellationToken) =>
        [.. (await projection.GetNodesByClassificationAsync([BactwinVocabulary.DataPoint], cancellationToken))
            .Select(n => (n.Id, (IReadOnlyDictionary<string, string>)n.Properties))];

    private async Task<IReadOnlyList<DataPointView>> DataPointsAtAsync(Guid targetId, OperatorSpecification spec, CancellationToken cancellationToken)
    {
        var ids = (await projection.GetEdgesAsync(BactwinVocabulary.IsAbout, objectId: targetId, subjectClassification: BactwinVocabulary.DataPoint, cancellationToken: cancellationToken))
            .Select(e => e.SubjectId).Distinct().ToList();
        var nodes = await projection.GetNodesAsync(ids, cancellationToken);
        return [.. nodes
            .Where(n => n.ClassificationIdentifier == BactwinVocabulary.DataPoint)
            .Select(n => View(n, spec, [targetId]))
            .OrderBy(v => v.Bas, StringComparer.Ordinal)];
    }

    private static string Status(SavePlan plan) => plan.Status.ToString().ToLowerInvariant();

    private DataPointAudit Audit(PlannedSave planned, Actor actor) => new()
    {
        TargetId = planned.TargetId,
        NodeId = planned.Plan.NodeId,
        PreviousNodeId = planned.Plan.Status == SaveStatus.Replaced ? planned.EditedNodeId : null,
        Bas = planned.Bas,
        Status = Status(planned.Plan),
        EventCount = planned.Plan.Events.Count,
        WarningCount = planned.Warnings.Count,
        Actor = actor.Name,
        CreatedAt = clock.GetUtcNow(),
    };

    private static SaveResult Result(PlannedSave planned, string? batchId) =>
        new(Status(planned.Plan), planned.Plan.NodeId, planned.Plan.Status == SaveStatus.Replaced ? planned.EditedNodeId : null,
            planned.Bas, planned.Plan.Events.Count, planned.Warnings, planned.Plan.Events.Count > 0 ? batchId : null);

    private static DataPointView View(GraphNode node, OperatorSpecification spec, IReadOnlyList<Guid> targets) =>
        new(node.Id,
            node.Properties.GetValueOrDefault(BactwinVocabulary.Bas),
            node.Properties.GetValueOrDefault(BactwinVocabulary.OrtsBas),
            DataPointInput.FromProperties(node.Properties, spec),
            targets,
            node.Properties.GetValueOrDefault(BactwinVocabulary.Version));
}
