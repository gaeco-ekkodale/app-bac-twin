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
using Gaeco.BacTwin.Api.Services;
using FastEndpoints;

namespace Gaeco.BacTwin.Api.Endpoints;

public sealed class ImportRequest
{
    public Guid BuildingId { get; set; }

    public IFormFile? File { get; set; }

    /// <summary>BACnet device instance of the imported objects (the AKS list carries none).</summary>
    public long DeviceInstance { get; set; } = 1100;

    /// <summary>First object instance assigned per object type.</summary>
    public long InstanceStart { get; set; } = 1;

    /// <summary>The information source block of the Orts-BAS from the list (level 2, e.g. ASP01) instead of the default.</summary>
    public bool SourceFromFile { get; set; } = true;

    /// <summary>JSON object place key -> target node id, for places the user assigned by hand.</summary>
    public string? PlaceMap { get; set; }

    /// <summary>false: preview only; true: save every row without errors.</summary>
    public bool Apply { get; set; }
}

public sealed class ImportEndpoint(ImportService importer) : Endpoint<ImportRequest, ImportResult>
{
    /// <summary>The largest AKS list (.xlsx) accepted; an export of 5,000 rows is far below.</summary>
    public const long MaxFileBytes = 10 * 1024 * 1024;

    public override void Configure()
    {
        Post("buildings/{buildingId}/import");
        AllowFileUploads();
        Summary(s => s.Summary = "Mass import of data points from an AKS list (.xlsx, at most 10 MB and 5,000 rows): preview with the checks per row, or apply.");
    }

    public override async Task HandleAsync(ImportRequest req, CancellationToken ct)
    {
        if (req.File is null || req.File.Length == 0)
        {
            await Send.ResultAsync(Results.Problem(detail: "Bitte eine AKS-Liste (.xlsx) hochladen.", statusCode: 400));
            return;
        }

        if (req.File.Length > MaxFileBytes)
        {
            await Send.ResultAsync(Results.Problem(detail: $"Die Datei ist größer als {MaxFileBytes / (1024 * 1024)} MB.", statusCode: 413));
            return;
        }

        Dictionary<string, Guid> placeMap;
        try
        {
            placeMap = string.IsNullOrWhiteSpace(req.PlaceMap)
                ? []
                : JsonSerializer.Deserialize<Dictionary<string, Guid>>(req.PlaceMap) ?? [];
        }
        catch (JsonException)
        {
            await Send.ResultAsync(Results.Problem(detail: "placeMap ist kein JSON-Objekt Ort -> Knoten-Id.", statusCode: 400));
            return;
        }

        try
        {
            await using var stream = new MemoryStream();
            await req.File.CopyToAsync(stream, ct);
            stream.Position = 0;
            var options = new ImportOptions(req.DeviceInstance, req.InstanceStart, req.SourceFromFile, placeMap);
            await Send.OkAsync(await importer.RunAsync(req.BuildingId, req.File.FileName, stream, options, req.Apply, Http.Actor(User), ct), ct);
        }
        catch (DataPointException ex)
        {
            await Send.ResultAsync(Http.Problem(ex));
        }
    }
}

public sealed class ImportListRequest
{
    [QueryParam]
    public Guid? BuildingId { get; set; }
}

public sealed class GetImportsEndpoint(ImportService importer) : Endpoint<ImportListRequest, IReadOnlyList<ImportListItem>>
{
    public override void Configure()
    {
        Get("imports");
        Summary(s => s.Summary = "Mass imports into the use case (of a building), newest first.");
    }

    public override async Task HandleAsync(ImportListRequest req, CancellationToken ct) =>
        await Send.OkAsync(await importer.GetImportsAsync(req.BuildingId, ct), ct);
}

public sealed class ImportIdRequest
{
    public Guid ImportId { get; set; }
}

public sealed class RevokeImportEndpoint(ImportService importer) : Endpoint<ImportIdRequest, RevokeResult>
{
    public override void Configure()
    {
        Delete("imports/{importId}");
        Summary(s => s.Summary = "Takes an import back: removes every data point it created.");
    }

    public override async Task HandleAsync(ImportIdRequest req, CancellationToken ct)
    {
        try
        {
            await Send.OkAsync(await importer.RevokeAsync(req.ImportId, Http.Actor(User), ct), ct);
        }
        catch (DataPointException ex)
        {
            await Send.ResultAsync(Http.Problem(ex));
        }
    }
}
