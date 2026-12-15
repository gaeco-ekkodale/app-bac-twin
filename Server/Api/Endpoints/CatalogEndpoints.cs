// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Api.Extensions;
using Gaeco.BacTwin.Api.Options;
using Gaeco.BacTwin.Api.Services;
using Gaeco.BacTwin.Domain.Bactwin;
using Gaeco.BacTwin.Domain.Repositories;
using FastEndpoints;
using Gaeco.Graph.Projection;
using Gaeco.UseCase.Projection;
using Microsoft.Extensions.Options;

namespace Gaeco.BacTwin.Api.Endpoints;

public sealed record CatalogEntry(string Code, string? De, string? En, string? Status, string? AmevUuid, IReadOnlyDictionary<string, string> Values);

public sealed record CatalogList(string Key, string Iri, string Name, IReadOnlyList<CatalogEntry> Items);

public sealed record CatalogView(string Version, IReadOnlyList<CatalogList> Lists, IReadOnlyList<CatalogEntry> Combinations);

/// <summary>GET /api/catalog - the selection lists of the form (generated from the AMEV libraries).</summary>
public sealed class GetCatalogEndpoint : EndpointWithoutRequest<CatalogView>
{
    private static readonly Lazy<CatalogView> View = new(() =>
    {
        var catalog = BactwinCatalog.Default;
        return new CatalogView(catalog.Version,
            [.. catalog.Enums.Select(e => new CatalogList(e.Local, e.Iri, e.Name, [.. e.Items.Select(Entry)]))],
            [.. catalog.Combinations.Select(Entry)]);
    });

    private static CatalogEntry Entry(CatalogItem item) =>
        new(item.Code, item.De, item.En, item.Status, item.AmevUuid, item.Values);

    public override void Configure()
    {
        Get("catalog");
        Summary(s => s.Summary = "Selection lists of the BAS blocks, BACnet object types and object templates (AMEV BACtwin).");
    }

    public override Task HandleAsync(CancellationToken ct) => Send.OkAsync(View.Value, ct);
}

/// <summary>GET /api/specs - operator specification of the default and of every portfolio.</summary>
public sealed class GetSpecsEndpoint(OperatorSpecService specs) : EndpointWithoutRequest<IReadOnlyList<PortfolioSpec>>
{
    public override void Configure()
    {
        Get("specs");
        Summary(s => s.Summary = "Operator specifications (Betreibervorgabe, AMEV library 3 sheet 27) per portfolio.");
    }

    public override async Task HandleAsync(CancellationToken ct) => await Send.OkAsync(await specs.ListAsync(ct), ct);
}

public sealed class SaveSpecRequest
{
    public string PortfolioKey { get; set; } = string.Empty;

    [FromBody]
    public OperatorSpecification Specification { get; set; } = new();
}

/// <summary>PUT /api/specs/{portfolioKey} - only for the app's admins: the specification drives the checks of every user.</summary>
public sealed class SaveSpecEndpoint(OperatorSpecService specs) : Endpoint<SaveSpecRequest, OperatorSpecification>
{
    public override void Configure()
    {
        Put("specs/{portfolioKey}");
        Policies(ClientRoleRequirement.AdminPolicy);
        Summary(s => s.Summary = "Store the operator specification of a portfolio ('default' for all portfolios without their own). Role admin.");
    }

    public override async Task HandleAsync(SaveSpecRequest req, CancellationToken ct)
    {
        if (!await specs.IsPortfolioKeyAsync(req.PortfolioKey, ct))
        {
            await Send.ResultAsync(Results.Problem(detail: $"'{req.PortfolioKey}' ist weder 'default' noch ein Portfolio des Use Case.", statusCode: 404));
            return;
        }

        var problems = OperatorSpecService.Problems(req.Specification);
        if (problems.Count > 0)
        {
            await Send.ResultAsync(Results.Problem(detail: string.Join(" ", problems), statusCode: 400));
            return;
        }

        await Send.OkAsync(await specs.SaveAsync(req.PortfolioKey, req.Specification, Http.Actor(User).Name, ct), ct);
    }
}

public sealed record MeView(bool CanEditSpecs);

/// <summary>GET /api/me - what the signed-in user may do in the app, for the client to show or hide.</summary>
public sealed class GetMeEndpoint(IOptions<KeycloakOptions> keycloak) : EndpointWithoutRequest<MeView>
{
    public override void Configure()
    {
        Get("me");
        Summary(s => s.Summary = "Whether the user may change the operator specifications (role admin).");
    }

    public override Task HandleAsync(CancellationToken ct)
    {
        var options = keycloak.Value;
        var admin = !options.RequireAuthentication || ClientRoleHandler.HasClientRole(User, options.ClientId, ClientRoleRequirement.AdminRole);
        return Send.OkAsync(new MeView(admin), ct);
    }
}

public sealed class GetUseCasesEndpoint(AssignedUseCases useCases, IUseCaseCatalog catalog) : EndpointWithoutRequest<UseCasesView>
{
    public override void Configure()
    {
        Get("usecases");
        Summary(s => s.Summary = $"The use cases assigned to the app, by name; the app names the one it works in with the header {AssignedUseCases.Header} (not needed with exactly one).");
    }

    public override async Task HandleAsync(CancellationToken ct) => await Send.OkAsync(await useCases.ListAsync(catalog, ct), ct);
}

public sealed record StatusView(int Nodes, int Edges, int DataPoints, string CatalogVersion, bool CaughtUp, long Pending, bool Rebuilding, string? LastError);

public sealed class GetStatusEndpoint(IProjectionRepository projection, IGraphProjectionProgress progress, IOptions<KeycloakOptions> keycloak)
    : EndpointWithoutRequest<StatusView>
{
    public override void Configure()
    {
        Get("status");
        Summary(s => s.Summary = "Size of the graph of the use case, data point count and how far the graph projection has read; its last error only for the client role admin.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var (nodes, edges) = await projection.CountAsync(ct);
        var dataPoints = (await projection.GetNodesByClassificationAsync([BactwinVocabulary.DataPoint], ct)).Count;
        var current = progress.Current;
        // The error text names hosts, topics and exceptions: internals for the app's admins only
        // (as GET /api/me: without authentication everybody counts as admin).
        var options = keycloak.Value;
        var admin = !options.RequireAuthentication || ClientRoleHandler.HasClientRole(User, options.ClientId, ClientRoleRequirement.AdminRole);
        var lastError = admin ? current.LastError : null;
        await Send.OkAsync(new StatusView(nodes, edges, dataPoints, BactwinCatalog.Default.Version,
            current.CaughtUp, current.Pending, current.Rebuilding, lastError), ct);
    }
}
