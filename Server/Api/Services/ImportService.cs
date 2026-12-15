// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Globalization;
using Gaeco.BacTwin.Api.Import;
using Gaeco.BacTwin.Domain.Bactwin;
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.BacTwin.Domain.Import;
using Gaeco.BacTwin.Domain.Models;
using Gaeco.BacTwin.Domain.Repositories;

namespace Gaeco.BacTwin.Api.Services;

public sealed record ImportOptions(
    long DeviceInstance,
    long InstanceStart,
    bool SourceFromFile,
    IReadOnlyDictionary<string, Guid> PlaceMap);

public sealed record ImportPlace(
    string Key,
    string? Storey,
    string? Room,
    string? Description,
    int Rows,
    Guid? TargetId,
    string? TargetName,
    string? TargetClassification,
    PlaceMatch Match);

public sealed record ImportTarget(Guid Id, string? Name, string ClassificationIdentifier, string Classification, string? Storey);

public sealed record ImportRow(
    int Row,
    string? SourceBas,
    string PlaceKey,
    Guid? TargetId,
    string? Bas,
    Guid? NodeId,
    Guid? ExistingNodeId,
    // new | existing | error; after the import: created | updated | replaced | unchanged | failed.
    string Status,
    DataPointInput Input,
    IReadOnlyList<Issue> Issues);

public sealed record ImportSummary(int Rows, int Ready, int WithWarnings, int WithErrors, int Saved, int Failed);

/// <param name="BatchId">The change batch of an applied import, null for a preview or when nothing changed.</param>
public sealed record ImportResult(
    Guid? ImportId,
    string? BatchId,
    string FileName,
    string Sheet,
    bool Applied,
    ImportSummary Summary,
    IReadOnlyList<ImportPlace> Places,
    IReadOnlyList<ImportTarget> Targets,
    IReadOnlyList<ImportRow> Rows);

public sealed record ImportListItem(
    Guid Id,
    Guid BuildingId,
    string FileName,
    int RowCount,
    int SavedCount,
    int FailedCount,
    int CreatedCount,
    string? Actor,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RevokedAt);

/// <param name="BatchId">The change batch sent, null when nothing was left to remove.</param>
public sealed record RevokeResult(Guid ImportId, int Removed, int AlreadyGone, int Failed, string? BatchId);

/// <summary>
/// Mass import of data points from an AKS list (.xlsx). Every row runs through the same checks as the form
/// (UC-6 2.10); the place of the row is resolved to a node of the selected building, the Orts-BAS is
/// proposed from that node, the BACnet object instances are assigned per object type. Applying saves
/// the rows without errors one by one through <see cref="DataPointService"/> and records the import so
/// that the data points it created can be removed together.
/// </summary>
public class ImportService(
    BuildingReadService buildings,
    DataPointService dataPoints,
    IProjectionRepository projection,
    IImportRepository imports,
    GraphVocabulary vocabulary,
    GraphScope scope,
    TimeProvider clock,
    ILogger<ImportService> logger)
{
    private static BactwinCatalog Catalog => BactwinCatalog.Default;

    public async Task<ImportResult> RunAsync(Guid buildingId, string fileName, Stream file, ImportOptions options, bool apply,
        Actor actor, CancellationToken cancellationToken)
    {
        var tree = await buildings.GetTreeAsync(buildingId, cancellationToken)
                   ?? throw new DataPointException(404, $"Gebäude {buildingId} ist nicht bekannt.");

        XlsxSheet sheet;
        try
        {
            sheet = XlsxSheetReader.Read(file);
        }
        catch (InvalidDataException ex)
        {
            throw new DataPointException(422, ex.Message);
        }
        catch (Exception ex) when (ex is System.IO.FileFormatException or DocumentFormat.OpenXml.Packaging.OpenXmlPackageException
                                       or System.Xml.XmlException)
        {
            // Also a part beyond XlsxSheetReader.MaxCharactersInPart (XmlException).
            throw new DataPointException(422, "Die Datei ist keine lesbare Excel-Arbeitsmappe (.xlsx) oder zu groß für einen Import.");
        }

        var columns = AksColumns.Resolve(sheet.Headers);
        if (columns.Missing.Count > 0)
            throw new DataPointException(422, $"Die Tabelle ist keine AKS-Liste, es fehlen die Spalten {string.Join(", ", columns.Missing)}.");

        var mapped = sheet.Rows.Select(r => AksMapper.Map(r, columns, Catalog)).ToList();

        // Places of the list -> nodes of the building.
        var targets = PlaceMatcher.Targets(tree, vocabulary);
        var byId = targets.ToDictionary(t => t.Id);
        var places = mapped.GroupBy(r => r.Place.Key).Select(g =>
        {
            var place = g.First().Place;
            var resolved = options.PlaceMap.TryGetValue(g.Key, out var chosen) && byId.TryGetValue(chosen, out var manual)
                ? new PlaceResolution(manual, PlaceMatch.Manual)
                : PlaceMatcher.Resolve(place, tree, vocabulary);
            return new ImportPlace(g.Key, place.Storey, place.Room, place.RoomDescription ?? place.StoreyDescription, g.Count(),
                resolved.Target?.Id, resolved.Target?.Name, resolved.Target?.ClassificationIdentifier, resolved.Match);
        }).ToList();
        var placeTarget = places.ToDictionary(p => p.Key, p => p.TargetId);

        var existing = (await projection.GetNodesByClassificationAsync([BactwinVocabulary.DataPoint], cancellationToken))
            .Select(n => (n.Id, Properties: (IReadOnlyDictionary<string, string>)n.Properties))
            .ToList();
        var existingByBas = existing
            .Where(n => n.Properties.ContainsKey(BactwinVocabulary.Bas))
            .GroupBy(n => n.Properties[BactwinVocabulary.Bas], StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var instances = new InstanceAllocator(options.DeviceInstance, options.InstanceStart, existing.Select(e => e.Properties));

        var targetCache = new Dictionary<Guid, (LocationChain Location, OperatorSpecification Spec)?>();
        var targetErrors = new Dictionary<Guid, string>();
        var batchRows = new Dictionary<string, int>(StringComparer.Ordinal);
        var batchAddresses = new Dictionary<(string Type, long Instance), int>();
        var rows = new List<ImportRow>();

        foreach (var row in mapped)
        {
            var issues = new List<Issue>(row.Notes);
            var targetId = placeTarget[row.Place.Key];
            if (targetId is not { } target)
            {
                issues.Add(new Issue("place", IssueSeverity.Error, "place", "Das Gebäude hat kein IFC-Modell, an das der Datenpunkt gehängt werden kann."));
                rows.Add(new ImportRow(row.Number, row.SourceBas, row.Place.Key, null, null, null, null, "error", row.Input, issues));
                continue;
            }

            if (!targetCache.TryGetValue(target, out var resolved))
            {
                try
                {
                    resolved = await dataPoints.ResolveTargetAsync(target, cancellationToken);
                }
                catch (DataPointException ex)
                {
                    targetErrors[target] = ex.Message;
                    resolved = null;
                }
                targetCache[target] = resolved;
            }

            if (resolved is not { } chain)
            {
                issues.Add(new Issue("place", IssueSeverity.Error, "place", targetErrors.GetValueOrDefault(target) ?? "Ziel nicht erreichbar."));
                rows.Add(new ImportRow(row.Number, row.SourceBas, row.Place.Key, target, null, null, null, "error", row.Input, issues));
                continue;
            }

            var (location, spec) = chain;
            var input = WithPlace(row, location, spec, options.SourceFromFile);
            var bas = BasCodec.Compose(input.Normalized(), spec, Catalog);
            var nodeId = BactwinVocabulary.NodeId(bas.Bas);
            var existingNode = existingByBas.TryGetValue(bas.Bas, out var found) ? found : default;
            Guid? existingId = existingNode.Properties is null ? null : existingNode.Id;

            input = input with { DeviceInstance = options.DeviceInstance, ObjectInstance = input.ObjectInstance ?? instances.Next(input.ObjectType, existingNode.Properties) };

            // Against the graph; duplicates inside the list are checked below: the BAS, and the BACnet address,
            // which the list may carry (object identifier column) instead of having it assigned above.
            var check = DataPointValidator.Validate(input, spec, Catalog,
                new ValidationContext(nodeId, existingId, existing, location));
            issues.AddRange(check.Issues);

            if (batchRows.TryGetValue(bas.Bas, out var first))
                issues.Add(new Issue("bas", IssueSeverity.Error, "duplicateInFile", $"Derselbe BAS steht schon in Zeile {first} der Liste."));
            (string Type, long Instance)? address = input is { ObjectType: { } type, ObjectInstance: { } instance } ? (type, instance) : null;
            if (address is { } a && batchAddresses.TryGetValue(a, out var other))
                issues.Add(new Issue("objectInstance", IssueSeverity.Error, "duplicateInFile",
                    $"Dieselbe BACnet-Adresse {a.Type}:{a.Instance} an Device {options.DeviceInstance} steht schon in Zeile {other} der Liste."));

            var hasErrors = issues.Any(i => i.Severity == IssueSeverity.Error);
            if (!hasErrors)
            {
                batchRows[bas.Bas] = row.Number;
                if (address is { } used)
                    batchAddresses[used] = row.Number;
            }

            rows.Add(new ImportRow(row.Number, row.SourceBas, row.Place.Key, target, bas.Bas, nodeId, existingId,
                hasErrors ? "error" : existingId is null ? "new" : "existing", input, issues));
        }

        Guid? importId = null;
        string? batchId = null;
        if (apply)
            (importId, batchId, rows) = await ApplyAsync(buildingId, fileName, rows, actor, cancellationToken);

        var summary = new ImportSummary(
            rows.Count,
            rows.Count(r => r.Status != "error" && r.Status != "failed"),
            rows.Count(r => r.Status != "error" && r.Issues.Any(i => i.Severity == IssueSeverity.Warning)),
            rows.Count(r => r.Status == "error"),
            rows.Count(r => r.Status is "created" or "updated" or "replaced" or "unchanged"),
            rows.Count(r => r.Status == "failed"));

        return new ImportResult(importId, batchId, fileName, sheet.Name, apply, summary, places,
            [.. targets.Select(t => new ImportTarget(t.Id, t.Name, t.ClassificationIdentifier, NodeValues.LocalName(t.ClassificationIdentifier), t.StoreyName))],
            rows);
    }

    public async Task<IReadOnlyList<ImportListItem>> GetImportsAsync(Guid? buildingId, CancellationToken cancellationToken) =>
        [.. (await imports.GetAllAsync(scope.UseCaseId, buildingId, cancellationToken)).Select(i => new ImportListItem(
            i.Id, i.BuildingId, i.FileName, i.RowCount, i.SavedCount, i.FailedCount,
            i.Items.Count(x => x.Status == "created"), i.Actor, i.CreatedAt, i.RevokedAt))];

    /// <summary>
    /// Removes every data point the import created (and that still hangs where the import put it), as one
    /// change batch.
    /// </summary>
    public async Task<RevokeResult> RevokeAsync(Guid importId, Actor actor, CancellationToken cancellationToken)
    {
        var import = await imports.GetAsync(importId, cancellationToken);
        if (import is null || import.UseCaseId != scope.UseCaseId)
            throw new DataPointException(404, $"Import {importId} ist im Use Case {scope.UseCaseId} nicht bekannt.");

        var created = import.Items.Where(x => x.Status == "created").Select(x => (x.TargetId, x.NodeId)).Distinct().ToList();
        var removed = await dataPoints.RemoveManyAsync(created, actor, cancellationToken);
        var gone = created.Count - removed.Count;

        await imports.MarkRevokedAsync(importId, clock.GetUtcNow(), cancellationToken);
        var batchId = removed.FirstOrDefault()?.BatchId;
        logger.LogInformation("Import {Import} taken back in batch {Batch}: {Removed} removed, {Gone} already gone.", importId, batchId, removed.Count, gone);
        return new RevokeResult(importId, removed.Count, gone, 0, batchId);
    }

    private async Task<(Guid, string?, List<ImportRow>)> ApplyAsync(Guid buildingId, string fileName, List<ImportRow> rows, Actor actor,
        CancellationToken cancellationToken)
    {
        var import = new DataPointImport
        {
            Id = Guid.NewGuid(),
            UseCaseId = scope.UseCaseId,
            BuildingId = buildingId,
            FileName = fileName,
            RowCount = rows.Count,
            Actor = actor.Name,
            CreatedAt = clock.GetUtcNow(),
        };

        // Every row without errors in one change batch: the import is applied as a whole or not at all.
        var ready = rows
            .Select((row, index) => (row, index))
            .Where(x => x.row.Status != "error" && x.row.TargetId is not null)
            .Select(x => new SaveRow(x.index, x.row.TargetId!.Value, x.row.Input, x.row.ExistingNodeId))
            .ToList();
        var saved = await dataPoints.SaveManyAsync(ready, actor, cancellationToken);

        var result = new List<ImportRow>(rows.Count);
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (saved.Saved.TryGetValue(index, out var ok))
            {
                import.Items.Add(new DataPointImportItem { Row = row.Row, TargetId = row.TargetId!.Value, NodeId = ok.NodeId, Bas = ok.Bas, Status = ok.Status });
                result.Add(row with { Status = ok.Status });
            }
            else if (saved.Failed.TryGetValue(index, out var ex))
            {
                result.Add(row with
                {
                    Status = "failed",
                    Issues = [.. row.Issues, .. ex.Issues.Count > 0 ? ex.Issues : [new Issue("bas", IssueSeverity.Error, "save", ex.Message)]],
                });
            }
            else
            {
                result.Add(row);
            }
        }

        import.SavedCount = import.Items.Count;
        import.FailedCount = result.Count(r => r.Status == "failed");
        await imports.AddAsync(import, cancellationToken);
        logger.LogInformation("Import {Import} of {File} into {Building} of use case {UseCase} in batch {Batch}: {Saved} saved, {Failed} failed, {Skipped} skipped.",
            import.Id, fileName, buildingId, import.UseCaseId, saved.BatchId, import.SavedCount, import.FailedCount, rows.Count(r => r.Status == "error"));
        return (import.Id, saved.BatchId, result);
    }

    /// <summary>
    /// Orts-BAS from the place in the graph; a block the graph has no value for comes from the place of the
    /// list; the first free block takes the information source of the list (e.g. ASP01).
    /// </summary>
    private static DataPointInput WithPlace(AksRow row, LocationChain location, OperatorSpecification spec, bool sourceFromFile)
    {
        var suggestions = OrtsBasSuggester.Suggest(location, spec);
        var blocks = suggestions.Select(s => s.Value).ToList();
        for (var i = 0; i < blocks.Count; i++)
            if (blocks[i] is null && AksMapper.PlaceCode(row.Place, spec.OrtsBlocks[i].Source) is { } code)
                blocks[i] = OrtsBasSuggester.Sanitize(code, spec.OrtsBlocks[i]);
        if (sourceFromFile && row.InformationSource is { } source)
        {
            var index = spec.OrtsBlocks.ToList().FindIndex(b => b.Source == OrtsSource.Free);
            if (index >= 0)
                blocks[index] = OrtsBasSuggester.Sanitize(source, spec.OrtsBlocks[index]);
        }

        return row.Input with
        {
            OrtsBlocks = blocks,
            TeilanlageNr = spec.Teilanlagen ? row.Input.TeilanlageNr ?? 0 : null,
        };
    }

    /// <summary>Next free object instance per object type on one device; a data point that exists keeps its address.</summary>
    private sealed class InstanceAllocator
    {
        private readonly long _device;
        private readonly long _start;
        private readonly HashSet<(string Type, long Instance)> _used = [];
        private readonly Dictionary<string, long> _next = new(StringComparer.Ordinal);

        public InstanceAllocator(long device, long start, IEnumerable<IReadOnlyDictionary<string, string>> existing)
        {
            _device = device;
            _start = start;
            foreach (var p in existing)
                if (Address(p) is { } a && a.Device == device)
                    _used.Add((a.Type, a.Instance));
        }

        public long? Next(string? type, IReadOnlyDictionary<string, string>? existingNode)
        {
            if (type is null)
                return null;
            if (existingNode is not null && Address(existingNode) is { } own && own.Device == _device && own.Type == type)
                return own.Instance;

            var n = _next.GetValueOrDefault(type, _start);
            while (_used.Contains((type, n)))
                n++;
            _used.Add((type, n));
            _next[type] = n + 1;
            return n;
        }

        private static (long Device, string Type, long Instance)? Address(IReadOnlyDictionary<string, string> p) =>
            p.TryGetValue(BactwinVocabulary.DeviceInstance, out var d) && long.TryParse(d, NumberStyles.Integer, CultureInfo.InvariantCulture, out var device)
            && p.TryGetValue(BactwinVocabulary.ObjectType, out var t)
            && p.TryGetValue(BactwinVocabulary.ObjectInstance, out var i) && long.TryParse(i, NumberStyles.Integer, CultureInfo.InvariantCulture, out var instance)
                ? (device, t, instance)
                : null;
    }
}
