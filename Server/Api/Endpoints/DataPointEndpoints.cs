// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Security.Claims;
using Gaeco.BacTwin.Api.Services;
using Gaeco.BacTwin.Domain.Bactwin;
using Gaeco.BacTwin.Domain.Graph;
using FastEndpoints;
using Gaeco.Graph.Projection;
using Microsoft.EntityFrameworkCore;

namespace Gaeco.BacTwin.Api.Endpoints;

internal static class Http
{
    /// <summary>The user's name for audits and the Keycloak <c>sub</c> for the <c>Actor</c> of graph events.</summary>
    public static Actor Actor(ClaimsPrincipal user)
    {
        var subject = user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return new Actor(user.FindFirst("preferred_username")?.Value ?? subject, subject);
    }

    /// <summary>ProblemDetails; the issues of a failed check travel along under <c>issues</c>.</summary>
    public static IResult Problem(DataPointException ex) =>
        Results.Problem(detail: ex.Message, statusCode: ex.StatusCode,
            extensions: ex.Issues.Count > 0 ? new Dictionary<string, object?> { ["issues"] = ex.Issues } : null);
}

public sealed class TargetRequest
{
    public Guid TargetId { get; set; }
}

/// <summary>GET /api/targets/{targetId}/datapoints - form context: parent chain, operator specification, Orts-BAS proposal, existing data points.</summary>
public sealed class GetDataPointContextEndpoint(DataPointService dataPoints) : Endpoint<TargetRequest, DataPointContext>
{
    public override void Configure()
    {
        Get("targets/{targetId}/datapoints");
        Summary(s => s.Summary = "Context for creating or editing a data point at a building, storey, space or element.");
    }

    public override async Task HandleAsync(TargetRequest req, CancellationToken ct)
    {
        try
        {
            await Send.OkAsync(await dataPoints.GetContextAsync(req.TargetId, ct), ct);
        }
        catch (DataPointException ex)
        {
            await Send.ResultAsync(Http.Problem(ex));
        }
    }
}

public sealed class DataPointRequest
{
    public Guid TargetId { get; set; }

    /// <summary>The data point being edited (null: a new one).</summary>
    public Guid? EditedNodeId { get; set; }

    public DataPointInput Input { get; set; } = new();
}

/// <summary>POST /api/targets/{targetId}/datapoints/check - composes the BAS and runs every check, sends nothing.</summary>
public sealed class CheckDataPointEndpoint(DataPointService dataPoints) : Endpoint<DataPointRequest, ValidationResult>
{
    public override void Configure()
    {
        Post("targets/{targetId}/datapoints/check");
        Summary(s => s.Summary = "Live check of the form (UC-6 2.10): resulting BAS, node id, errors and warnings per field.");
    }

    public override async Task HandleAsync(DataPointRequest req, CancellationToken ct)
    {
        try
        {
            await Send.OkAsync(await dataPoints.ValidateAsync(req.TargetId, req.Input, req.EditedNodeId, ct), ct);
        }
        catch (DataPointException ex)
        {
            await Send.ResultAsync(Http.Problem(ex));
        }
    }
}

/// <summary>POST /api/targets/{targetId}/datapoints - saves (creates or edits) the data point via graph change events.</summary>
public sealed class SaveDataPointEndpoint(DataPointService dataPoints) : Endpoint<DataPointRequest, SaveResult>
{
    public override void Configure()
    {
        Post("targets/{targetId}/datapoints");
        Summary(s =>
        {
            s.Summary = "Save the data point as one change batch: NodeUpserted mont:BACtwinDataPoint (uuidv5 over the BAS) and RelationUpserted mont:isAbout.";
            s.Description = "status: created | updated | replaced | unchanged; batchId: the batch sent (see batches/{batchId}). 422 with issues when a check fails (nothing is sent).";
        });
    }

    public override async Task HandleAsync(DataPointRequest req, CancellationToken ct)
    {
        try
        {
            await Send.OkAsync(await dataPoints.SaveAsync(req.TargetId, req.Input, req.EditedNodeId, Http.Actor(User), ct), ct);
        }
        catch (DataPointException ex)
        {
            await Send.ResultAsync(Http.Problem(ex));
        }
    }
}

public sealed class RemoveDataPointRequest
{
    public Guid TargetId { get; set; }

    public Guid NodeId { get; set; }
}

/// <summary>DELETE /api/targets/{targetId}/datapoints/{nodeId}</summary>
public sealed class RemoveDataPointEndpoint(DataPointService dataPoints) : Endpoint<RemoveDataPointRequest, RemoveResult>
{
    public override void Configure()
    {
        Delete("targets/{targetId}/datapoints/{nodeId}");
        Summary(s => s.Summary = "Remove the data point from the building object as one change batch (RelationDeleted; NodeDeleted when it has no other link).");
    }

    public override async Task HandleAsync(RemoveDataPointRequest req, CancellationToken ct)
    {
        try
        {
            await Send.OkAsync(await dataPoints.RemoveAsync(req.TargetId, req.NodeId, Http.Actor(User), ct), ct);
        }
        catch (DataPointException ex)
        {
            await Send.ResultAsync(Http.Problem(ex));
        }
    }
}

public sealed class NodeRequest
{
    public Guid NodeId { get; set; }
}

/// <summary>GET /api/datapoints/{nodeId}</summary>
public sealed class GetDataPointEndpoint(DataPointService dataPoints) : Endpoint<NodeRequest, DataPointView>
{
    public override void Configure()
    {
        Get("datapoints/{nodeId}");
        Summary(s => s.Summary = "One data point node with its form values and link targets.");
    }

    public override async Task HandleAsync(NodeRequest req, CancellationToken ct)
    {
        var view = await dataPoints.GetAsync(req.NodeId, ct);
        if (view is null)
            await Send.NotFoundAsync(ct);
        else
            await Send.OkAsync(view, ct);
    }
}

public sealed class BatchRequest
{
    public string BatchId { get; set; } = string.Empty;
}

public sealed record BatchView(string BatchId, int Nodes, int Relations, int Conflicts);

public sealed class GetBatchEndpoint(IGraphQueries graph, GraphScope scope) : Endpoint<BatchRequest, BatchView>
{
    public override void Configure()
    {
        Get("batches/{batchId}");
        Summary(s => s.Summary = "A batch BACtwin sent, once the event router applied it to the use case (404 until then, or when it was rejected: see the Event Router).");
    }

    public override async Task HandleAsync(BatchRequest req, CancellationToken ct)
    {
        var useCase = scope.UseCaseId;
        var batch = await graph.Batches
            .Where(b => b.UseCaseId == useCase && b.BatchId == req.BatchId)
            .Select(b => new BatchView(b.BatchId, b.Nodes, b.Relations, b.Conflicts))
            .FirstOrDefaultAsync(ct);
        if (batch is null)
            await Send.NotFoundAsync(ct);
        else
            await Send.OkAsync(batch, ct);
    }
}
