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

namespace Gaeco.BacTwin.Domain.Bactwin;

/// <summary>One value of a selection list: the abbreviation as it stands in the BAS, plus AMEV metadata.</summary>
public sealed record CatalogItem(string Code, IReadOnlyDictionary<string, string> Values)
{
    public string? De => Values.GetValueOrDefault("de");

    public string? En => Values.GetValueOrDefault("en");

    /// <summary>"nicht mehr verwenden", "Platzhalterkennung" or null.</summary>
    public string? Status => Values.GetValueOrDefault("status");

    public string? AmevUuid => Values.GetValueOrDefault("amevUuid");

    public bool IsDeprecated => Status == BactwinCatalog.StatusDeprecated;

    public bool IsPlaceholder => Status == BactwinCatalog.StatusPlaceholder;
}

/// <summary>A selection list (guideline <c>PropertyEnum</c>) of the catalog.</summary>
public sealed class CatalogEnum(string iri, string local, string name, IReadOnlyList<CatalogItem> items)
{
    private readonly Dictionary<string, CatalogItem> _byCode = items.ToDictionary(i => i.Code, StringComparer.Ordinal);

    public string Iri { get; } = iri;

    public string Local { get; } = local;

    public string Name { get; } = name;

    public IReadOnlyList<CatalogItem> Items { get; } = items;

    public CatalogItem? Find(string? code) => code is null ? null : _byCode.GetValueOrDefault(code);

    public bool Contains(string? code) => code is not null && _byCode.ContainsKey(code);
}

/// <summary>
/// The AMEV BACtwin catalog (ontology/bactwin-catalog.json, generated from the AMEV libraries):
/// the selection lists of the BAS blocks, the BACnet object types and the object templates. Embedded
/// in the assembly, so the app checks against exactly the version its guideline was generated from.
/// </summary>
public sealed class BactwinCatalog
{
    public const string StatusDeprecated = "nicht mehr verwenden";
    public const string StatusPlaceholder = "Platzhalterkennung";

    /// <summary>Medium kinds (Values "kind" of the medium list).</summary>
    public const string KindMedium = "medium";
    public const string KindFixed = "fixed";
    public const string KindPattern = "pattern";

    private readonly Dictionary<string, CatalogEnum> _enums;

    private BactwinCatalog(Dictionary<string, CatalogEnum> enums, IReadOnlyList<CatalogItem> combinations, string version)
    {
        _enums = enums;
        Combinations = combinations;
        Version = version;
    }

    /// <summary>E.g. "BACtwin 2026 AMEV1.2", written to every node (bactwinVersion).</summary>
    public string Version { get; }

    public IReadOnlyCollection<CatalogEnum> Enums => _enums.Values;

    /// <summary>The medium + position combinations AMEV lists explicitly (block 4).</summary>
    public IReadOnlyList<CatalogItem> Combinations { get; }

    public CatalogEnum Gewerk => _enums["bactwinGewerk"];
    public CatalogEnum Anlage => _enums["bactwinAnlage"];
    public CatalogEnum Baugruppe => _enums["bactwinBaugruppe"];
    public CatalogEnum Medium => _enums["bactwinMedium"];
    public CatalogEnum Position => _enums["bactwinPosition"];
    public CatalogEnum Aggregat => _enums["bactwinAggregat"];
    public CatalogEnum Betriebsmittel => _enums["bactwinBetriebsmittel"];
    public CatalogEnum Funktion => _enums["bactwinFunktion"];
    public CatalogEnum Erweiterung => _enums["bactwinErweiterung"];
    public CatalogEnum ObjectType => _enums["bacnetObjectType"];
    public CatalogEnum ObjectTemplate => _enums["bactwinObjectTemplate"];

    /// <summary>The positions AMEV lists for a medium; empty when it lists none.</summary>
    public IReadOnlyList<string> ListedPositions(string medium) =>
        Medium.Find(medium)?.Values.GetValueOrDefault("listedPositions") is { Length: > 0 } listed
            ? listed.Split(',')
            : [];

    private static readonly Lazy<BactwinCatalog> Embedded = new(() =>
    {
        using var stream = typeof(BactwinCatalog).Assembly.GetManifestResourceStream("Gaeco.BacTwin.Domain.bactwin-catalog.json")
                           ?? throw new InvalidOperationException("bactwin-catalog.json is not embedded.");
        return Load(stream);
    });

    /// <summary>The catalog compiled into the app.</summary>
    public static BactwinCatalog Default => Embedded.Value;

    public static BactwinCatalog Load(Stream json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var enums = new Dictionary<string, CatalogEnum>(StringComparer.Ordinal);
        foreach (var p in root.GetProperty("properties").EnumerateArray())
        {
            if (p.GetProperty("type").GetString() != "enum")
                continue;
            var local = p.GetProperty("local").GetString()!;
            enums[local] = new CatalogEnum(p.GetProperty("iri").GetString()!, local, p.GetProperty("name").GetString()!,
                [.. p.GetProperty("items").EnumerateArray().Select(Item)]);
        }

        var source = root.GetProperty("source");
        var version = $"BACtwin {source.GetProperty("date").GetString()![..4]} {source.GetProperty("version").GetString()}";
        return new BactwinCatalog(enums, [.. root.GetProperty("medium4Combinations").EnumerateArray().Select(Item)], version);
    }

    private static CatalogItem Item(JsonElement item) =>
        new(item.GetProperty("name").GetString()!,
            item.GetProperty("values").EnumerateObject().ToDictionary(v => v.Name, v => v.Value.GetString() ?? string.Empty, StringComparer.Ordinal));
}
