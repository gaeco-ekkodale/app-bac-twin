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

namespace Gaeco.BacTwin.Domain.Bactwin;

/// <summary>
/// The edit form of a BACtwin data point (one BACnet object). Abbreviations as in the BAS (with
/// tilde padding, e.g. <c>MW~</c>), numbers as numbers. Empty optional blocks are null.
/// </summary>
public sealed record DataPointInput
{
    /// <summary>The Orts-BAS blocks in the order of the operator specification.</summary>
    public IReadOnlyList<string?> OrtsBlocks { get; init; } = [];

    public string? Gewerk { get; init; }
    public string? Anlage { get; init; }
    public int? AnlageNr { get; init; }
    public int? TeilanlageNr { get; init; }
    public string? Baugruppe { get; init; }
    public int? BaugruppeNr { get; init; }
    public string? Medium { get; init; }
    public string? Position { get; init; }
    public string? Aggregat { get; init; }
    public int? AggregatNr { get; init; }
    public string? Betriebsmittel { get; init; }
    public int? BetriebsmittelNr { get; init; }
    public string? Funktion { get; init; }
    public int? FunktionNr { get; init; }
    public string? Erweiterung { get; init; }

    public string? ObjectType { get; init; }
    public long? DeviceInstance { get; init; }
    public long? ObjectInstance { get; init; }
    public string? ObjectTemplate { get; init; }
    public string? Description { get; init; }
    public string? Endpoint { get; init; }

    /// <summary>Copy with every string trimmed and empty strings as null.</summary>
    public DataPointInput Normalized() => this with
    {
        OrtsBlocks = [.. OrtsBlocks.Select(Clean)],
        Gewerk = Clean(Gewerk),
        Anlage = Clean(Anlage),
        Baugruppe = Clean(Baugruppe),
        Medium = Clean(Medium),
        Position = Clean(Position),
        Aggregat = Clean(Aggregat),
        Betriebsmittel = Clean(Betriebsmittel),
        Funktion = Clean(Funktion),
        Erweiterung = Clean(Erweiterung),
        ObjectType = Clean(ObjectType),
        ObjectTemplate = Clean(ObjectTemplate),
        Description = Clean(Description),
        Endpoint = Clean(Endpoint),
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// The node values of this data point, keyed by guideline property identifier. Every property of
    /// the class is present; null means "not set" (and removes a value the node had).
    /// </summary>
    public Dictionary<string, string?> ToProperties(string ortsBas, string bas, string version)
    {
        static string? N(long? value) => value?.ToString(CultureInfo.InvariantCulture);

        return new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [BactwinVocabulary.Bas] = bas,
            [BactwinVocabulary.OrtsBas] = ortsBas,
            [BactwinVocabulary.Gewerk] = Gewerk,
            [BactwinVocabulary.Anlage] = Anlage,
            [BactwinVocabulary.AnlageNr] = N(AnlageNr),
            [BactwinVocabulary.TeilanlageNr] = N(TeilanlageNr),
            [BactwinVocabulary.Baugruppe] = Baugruppe,
            [BactwinVocabulary.BaugruppeNr] = N(BaugruppeNr),
            [BactwinVocabulary.Medium] = Medium,
            [BactwinVocabulary.Position] = Position,
            [BactwinVocabulary.Aggregat] = Aggregat,
            [BactwinVocabulary.AggregatNr] = N(AggregatNr),
            [BactwinVocabulary.Betriebsmittel] = Betriebsmittel,
            [BactwinVocabulary.BetriebsmittelNr] = N(BetriebsmittelNr),
            [BactwinVocabulary.Funktion] = Funktion,
            [BactwinVocabulary.FunktionNr] = N(FunktionNr),
            [BactwinVocabulary.Erweiterung] = Erweiterung,
            [BactwinVocabulary.ObjectType] = ObjectType,
            [BactwinVocabulary.DeviceInstance] = N(DeviceInstance),
            [BactwinVocabulary.ObjectInstance] = N(ObjectInstance),
            [BactwinVocabulary.ObjectTemplate] = ObjectTemplate,
            [BactwinVocabulary.Description] = Description,
            [BactwinVocabulary.Endpoint] = Endpoint,
            [BactwinVocabulary.Version] = version,
            [BactwinVocabulary.Name] = bas,
        };
    }

    /// <summary>Reads the form back from the values of a data point node.</summary>
    public static DataPointInput FromProperties(IReadOnlyDictionary<string, string> p, OperatorSpecification spec)
    {
        string? S(string key) => p.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : null;
        int? I(string key) => int.TryParse(S(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;
        long? L(string key) => long.TryParse(S(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

        var orts = S(BactwinVocabulary.OrtsBas);
        var blocks = orts is null ? [] : orts.Split(spec.Separator).Select(b => (string?)b).ToList();

        return new DataPointInput
        {
            OrtsBlocks = blocks,
            Gewerk = S(BactwinVocabulary.Gewerk),
            Anlage = S(BactwinVocabulary.Anlage),
            AnlageNr = I(BactwinVocabulary.AnlageNr),
            TeilanlageNr = I(BactwinVocabulary.TeilanlageNr),
            Baugruppe = S(BactwinVocabulary.Baugruppe),
            BaugruppeNr = I(BactwinVocabulary.BaugruppeNr),
            Medium = S(BactwinVocabulary.Medium),
            Position = S(BactwinVocabulary.Position),
            Aggregat = S(BactwinVocabulary.Aggregat),
            AggregatNr = I(BactwinVocabulary.AggregatNr),
            Betriebsmittel = S(BactwinVocabulary.Betriebsmittel),
            BetriebsmittelNr = I(BactwinVocabulary.BetriebsmittelNr),
            Funktion = S(BactwinVocabulary.Funktion),
            FunktionNr = I(BactwinVocabulary.FunktionNr),
            Erweiterung = S(BactwinVocabulary.Erweiterung),
            ObjectType = S(BactwinVocabulary.ObjectType),
            DeviceInstance = L(BactwinVocabulary.DeviceInstance),
            ObjectInstance = L(BactwinVocabulary.ObjectInstance),
            ObjectTemplate = S(BactwinVocabulary.ObjectTemplate),
            Description = S(BactwinVocabulary.Description),
            Endpoint = S(BactwinVocabulary.Endpoint),
        };
    }
}
