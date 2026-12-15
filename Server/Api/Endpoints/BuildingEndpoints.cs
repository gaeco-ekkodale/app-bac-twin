// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Api.Services;
using Gaeco.BacTwin.Domain.Graph;
using FastEndpoints;

namespace Gaeco.BacTwin.Api.Endpoints;

public sealed class BuildingRequest
{
    public Guid BuildingId { get; set; }
}

/// <summary>GET /api/buildings - buildings known from the graph.</summary>
public sealed class GetBuildingsEndpoint(BuildingReadService buildings) : EndpointWithoutRequest<IReadOnlyList<BuildingSummary>>
{
    public override void Configure()
    {
        Get("buildings");
        Summary(s => s.Summary = "Buildings of the use case (IBPDI buildings, plus IFC buildings no IBPDI building points at). Buildings with an IFC model first.");
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(await buildings.GetBuildingsAsync(ct), ct);
}

/// <summary>GET /api/buildings/{buildingId}/tree - storeys, spaces and elements.</summary>
public sealed class GetBuildingTreeEndpoint(BuildingReadService buildings) : Endpoint<BuildingRequest, BuildingTree>
{
    public override void Configure()
    {
        Get("buildings/{buildingId}/tree");
        Summary(s => s.Summary = "Storey -> space -> element tree derived from aggregates/containsElement. Elements contained directly in a storey are listed under storeys[].elements.");
    }

    public override async Task HandleAsync(BuildingRequest req, CancellationToken ct)
    {
        var tree = await buildings.GetTreeAsync(req.BuildingId, ct);
        if (tree is null)
            await Send.NotFoundAsync(ct);
        else
            await Send.OkAsync(tree, ct);
    }
}

/// <summary>GET /api/buildings/{buildingId}/datapoints - every data point of the building.</summary>
public sealed class GetBuildingDataPointsEndpoint(BuildingReadService buildings) : Endpoint<BuildingRequest, IReadOnlyList<BuildingDataPoint>>
{
    public override void Configure()
    {
        Get("buildings/{buildingId}/datapoints");
        Summary(s => s.Summary = "BACtwin data points of the building, at the building, its storeys, spaces and elements.");
    }

    public override async Task HandleAsync(BuildingRequest req, CancellationToken ct)
    {
        var result = await buildings.GetBuildingDataPointsAsync(req.BuildingId, ct);
        if (result is null)
            await Send.NotFoundAsync(ct);
        else
            await Send.OkAsync(result, ct);
    }
}

public sealed class SearchElementsRequest
{
    [QueryParam]
    public Guid? BuildingId { get; set; }

    [QueryParam]
    public string? Q { get; set; }

    [QueryParam]
    public int? Limit { get; set; }
}

/// <summary>GET /api/elements/search?buildingId=&amp;q=&amp;limit=</summary>
public sealed class SearchElementsEndpoint(BuildingReadService buildings) : Endpoint<SearchElementsRequest, IReadOnlyList<ElementHit>>
{
    public override void Configure()
    {
        Get("elements/search");
        Summary(s => s.Summary = "Element search by name, class (e.g. IfcDoor) or GlobalId; within a building when buildingId is given.");
    }

    public override async Task HandleAsync(SearchElementsRequest req, CancellationToken ct)
    {
        var limit = Math.Clamp(req.Limit ?? 100, 1, 1000);
        var result = await buildings.SearchAsync(req.BuildingId, req.Q, limit, ct);
        if (result is null)
            await Send.NotFoundAsync(ct);
        else
            await Send.OkAsync(result, ct);
    }
}
