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
using Gaeco.BacTwin.Domain.Bactwin;
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.BacTwin.Domain.Repositories;
using Gaeco.Graph.Contracts;
using Gaeco.Graph.Projection;

namespace Gaeco.BacTwin.Api.Services;

/// <summary>
/// Withdraws the links of data points whose place was archived (deleted by hand, or withdrawn by every
/// source, e.g. an IFC model taken back), and a data point left without a link. Runs per assigned use case
/// whenever its graph is caught up, because it follows from what the graph holds as a whole, and writes
/// into that use case. Idempotent: a withdrawal sent twice changes nothing; a failed send is tried again
/// at the next catch-up.
/// </summary>
public sealed class DataPointCleanup(
    IProjectionRepository projection,
    IGraphWriter writer,
    GraphScope scope,
    ILogger<DataPointCleanup> logger) : IGraphProjectionHandler
{
    public Task OnBatchAppliedAsync(GraphChanges changes, CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task OnCaughtUpAsync(Guid useCaseId, CancellationToken cancellationToken)
    {
        scope.Use(useCaseId);
        var gone = await projection.GetLinksToArchivedAsync(BactwinVocabulary.IsAbout, BactwinVocabulary.DataPoint, cancellationToken);
        if (gone.Count == 0)
            return;

        var events = new List<InboxEvent>();
        foreach (var target in gone.Select(e => e.ObjectId).Distinct())
        {
            var dataPoints = gone.Where(e => e.ObjectId == target).Select(e => e.SubjectId).Distinct().ToList();
            // A data point keeps its node while it has a link to an active place (the visible relations).
            var links = new List<Domain.Models.GraphEdge>(gone.Where(e => e.ObjectId == target));
            foreach (var dataPoint in dataPoints)
                links.AddRange(await projection.GetEdgesAsync(BactwinVocabulary.IsAbout, subjectId: dataPoint,
                    subjectClassification: BactwinVocabulary.DataPoint, cancellationToken: cancellationToken));
            events.AddRange(LinkRemovalPlanner.Plan(scope.UseCaseId, target, links));
        }

        var distinct = events.Distinct().ToList();
        try
        {
            var batchId = await writer.SendChangesAsync(scope.UseCaseId, distinct, actor: null, cancellationToken);
            logger.LogInformation("{Places} place(s) of data points archived in use case {UseCase}: {Count} withdrawal(s) in batch {Batch}.",
                gone.Select(e => e.ObjectId).Distinct().Count(), useCaseId, distinct.Count, batchId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Withdrawing the links to archived places failed; tried again at the next catch-up.");
        }
    }
}
