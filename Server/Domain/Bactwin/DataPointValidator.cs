// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.RegularExpressions;

namespace Gaeco.BacTwin.Domain.Bactwin;

public enum IssueSeverity
{
    Error,
    Warning,
}

/// <summary>
/// One finding of a check. <paramref name="Field"/> is the form field it belongs to (camelCase name of
/// <see cref="DataPointInput"/>, <c>ortsBlocks.{i}</c> for an Orts-BAS block, <c>bas</c> for the whole key).
/// </summary>
public sealed record Issue(string Field, IssueSeverity Severity, string Code, string Message);

/// <summary>What the checks need to know beyond the form.</summary>
/// <param name="NodeId">The id the data point gets (UUIDv5 over the BAS).</param>
/// <param name="EditedNodeId">The data point being edited, if any: its own BAS and address do not count as duplicates.</param>
/// <param name="OtherDataPoints">Values of every other data point of the use case (uniqueness of BAS and address).</param>
/// <param name="Location">The parent chain of the selected building object (Orts-BAS plausibility).</param>
public sealed record ValidationContext(
    Guid NodeId,
    Guid? EditedNodeId,
    IReadOnlyCollection<(Guid Id, IReadOnlyDictionary<string, string> Properties)> OtherDataPoints,
    LocationChain? Location);

public sealed record ValidationResult(ComposedBas Bas, Guid NodeId, IReadOnlyList<Issue> Issues)
{
    public bool HasErrors => Issues.Any(i => i.Severity == IssueSeverity.Error);
}

/// <summary>
/// The field checks of UC-6 2.10. The event router does not check values (every value is a string), so
/// everything a BACtwin node must satisfy is checked here, before sending.
/// </summary>
public static class DataPointValidator
{
    /// <summary>BACnet instance numbers are 22 bit; 4194303 is reserved (unconfigured / wildcard).</summary>
    public const long MaxInstance = 4194302;

    /// <summary>The free texts (description, endpoint) are node values of the graph, not documents.</summary>
    public const int MaxTextLength = 255;

    /// <summary>Extension block -> the BACnet object type the referenced object must have (UC-6 2.10).</summary>
    private static readonly Dictionary<string, string> ExtensionObjectType = new(StringComparer.Ordinal)
    {
        ["TL"] = "TL",
        ["EE"] = "EE",
        ["ZP"] = "SCH",
    };

    public static ValidationResult Validate(DataPointInput raw, OperatorSpecification spec, BactwinCatalog catalog, ValidationContext context)
    {
        var input = raw.Normalized();
        var bas = BasCodec.Compose(input, spec, catalog);
        var issues = new List<Issue>();
        void Error(string field, string code, string message) => issues.Add(new Issue(field, IssueSeverity.Error, code, message));
        void Warn(string field, string code, string message) => issues.Add(new Issue(field, IssueSeverity.Warning, code, message));

        CheckOrtsBas(input, spec, context.Location, Error, Warn);

        // Blocks 1-8: required blocks, enum membership, AMEV status, numbers.
        CheckCode("gewerk", "Gewerk", input.Gewerk, catalog.Gewerk, required: true, Error, Warn);
        CheckCode("anlage", "Anlage", input.Anlage, catalog.Anlage, required: true, Error, Warn);
        CheckNumber("anlageNr", "Anlagennummer", input.Anlage, input.AnlageNr, 2, Error);
        if (spec.Teilanlagen)
        {
            if (input.TeilanlageNr is null)
                Error("teilanlageNr", "required", "Teilanlage ist laut Betreibervorgabe anzugeben (00 = Gesamtanlage).");
            else if (input.TeilanlageNr is < 0 or > 99)
                Error("teilanlageNr", "range", "Teilanlage muss zwischen 00 und 99 liegen.");
        }
        else if (input.TeilanlageNr is not null)
        {
            Error("teilanlageNr", "notAllowed", "Die Betreibervorgabe sieht keine Teilanlagen vor.");
        }

        CheckCode("baugruppe", "Baugruppe", input.Baugruppe, catalog.Baugruppe, required: false, Error, Warn);
        CheckNumber("baugruppeNr", "Baugruppennummer", input.Baugruppe, input.BaugruppeNr, 2, Error);
        CheckMediumPosition(input, catalog, Error, Warn);
        CheckCode("aggregat", "Aggregat", input.Aggregat, catalog.Aggregat, required: false, Error, Warn);
        CheckNumber("aggregatNr", "Aggregatnummer", input.Aggregat, input.AggregatNr, 2, Error);
        CheckCode("betriebsmittel", "Betriebsmittel", input.Betriebsmittel, catalog.Betriebsmittel, required: false, Error, Warn);
        CheckNumber("betriebsmittelNr", "Betriebsmittelnummer", input.Betriebsmittel, input.BetriebsmittelNr, spec.FunctionNumberDigits, Error);
        CheckCode("funktion", "BM-Funktion", input.Funktion, catalog.Funktion, required: true, Error, Warn);
        CheckNumber("funktionNr", "Funktionsnummer", input.Funktion, input.FunktionNr, spec.FunctionNumberDigits, Error);
        if (input.Funktion is not null && input.FunktionNr is null)
            Error("funktionNr", "required", "Die BM-Funktion braucht eine Nummer.");
        CheckCode("erweiterung", "Erweiterung", input.Erweiterung, catalog.Erweiterung, required: false, Error, Warn);

        if (spec.GewerkFormat != GewerkFormat.Numeric && input.Gewerk is not null
            && catalog.Gewerk.Find(input.Gewerk)?.Values.GetValueOrDefault(spec.GewerkFormat == GewerkFormat.Vdi ? "vdi" : "letter") is null)
            Error("gewerk", "format", $"Für Gewerk {input.Gewerk} gibt es kein Kürzel im Format {spec.GewerkFormat}.");

        CheckBacnet(input, catalog, Error);
        if (input.Description is { Length: > MaxTextLength })
            Error("description", "length", $"Die Beschreibung darf höchstens {MaxTextLength} Zeichen haben.");
        if (input.Endpoint is { Length: > MaxTextLength })
            Error("endpoint", "length", $"Der BACnet-Endpunkt darf höchstens {MaxTextLength} Zeichen haben.");

        // Whole key.
        if (bas.Bas.Length > spec.MaxTotalLength)
            Error("bas", "length", $"BAS hat {bas.Bas.Length} Zeichen, BACnet Object_Name erlaubt laut Vorgabe höchstens {spec.MaxTotalLength}.");

        foreach (var (id, properties) in context.OtherDataPoints)
        {
            if (id == context.EditedNodeId)
                continue;
            if (properties.GetValueOrDefault(BactwinVocabulary.Bas) == bas.Bas)
                Error("bas", "duplicate", "Dieser BAS ist im Portfolio bereits vergeben (AMEV 2.1: eindeutig im Immobilienportfolio).");
            if (input.DeviceInstance is { } device && input.ObjectInstance is { } instance && input.ObjectType is { } type
                && properties.GetValueOrDefault(BactwinVocabulary.DeviceInstance) == device.ToString()
                && properties.GetValueOrDefault(BactwinVocabulary.ObjectInstance) == instance.ToString()
                && properties.GetValueOrDefault(BactwinVocabulary.ObjectType) == type)
                Error("objectInstance", "duplicate",
                    $"BACnet-Adresse {type}:{instance} an Device {device} ist bereits einem anderen Datenpunkt ({properties.GetValueOrDefault(BactwinVocabulary.Bas)}) zugeordnet.");
        }

        return new ValidationResult(bas, context.NodeId, issues);
    }

    private static void CheckOrtsBas(DataPointInput input, OperatorSpecification spec, LocationChain? location,
        Action<string, string, string> error, Action<string, string, string> warn)
    {
        if (input.OrtsBlocks.Count > spec.OrtsBlocks.Count)
            error("ortsBlocks", "count", $"Die Betreibervorgabe hat {spec.OrtsBlocks.Count} Orts-BAS-Blöcke, nicht {input.OrtsBlocks.Count}.");

        for (var i = 0; i < spec.OrtsBlocks.Count; i++)
        {
            var block = spec.OrtsBlocks[i];
            var value = i < input.OrtsBlocks.Count ? input.OrtsBlocks[i] : null;
            var field = $"ortsBlocks.{i}";
            if (value is null)
            {
                if (block.Required)
                    error(field, "required", $"{block.Label} ist Pflicht.");
                continue;
            }

            if (value.Contains(spec.Separator, StringComparison.Ordinal) || value.Contains(BasCodec.SubPlantSeparator))
                error(field, "separator", $"{block.Label} darf keine Trennzeichen ('{spec.Separator}', '°') enthalten.");
            else if (!Regex.IsMatch(value, $"^[{block.Characters}]+$"))
                error(field, "characters", $"{block.Label} enthält unzulässige Zeichen (erlaubt: {block.Characters}).");

            if (block.FixedLength ? value.Length != block.MaxLength : value.Length > block.MaxLength)
                error(field, "length", block.FixedLength
                    ? $"{block.Label} muss genau {block.MaxLength} Zeichen haben (hat {value.Length})."
                    : $"{block.Label} darf höchstens {block.MaxLength} Zeichen haben (hat {value.Length}).");
        }

        var orts = string.Join(spec.Separator, input.OrtsBlocks.Where(b => b is not null));
        if (orts.Length > spec.MaxOrtsLength)
            error("ortsBlocks", "length", $"Orts-BAS hat {orts.Length} Zeichen, die Betreibervorgabe erlaubt {spec.MaxOrtsLength}.");

        // Plausibility against the selected place: the building block should be the building code.
        if (location?.BuildingCode is { Length: > 0 } code)
        {
            for (var i = 0; i < spec.OrtsBlocks.Count && i < input.OrtsBlocks.Count; i++)
            {
                if (spec.OrtsBlocks[i].Source != OrtsSource.BuildingCode || input.OrtsBlocks[i] is not { } value)
                    continue;
                if (!value.Contains(OrtsBasSuggester.Sanitize(code, spec.OrtsBlocks[i]), StringComparison.OrdinalIgnoreCase))
                    warn($"ortsBlocks.{i}", "location",
                        $"{spec.OrtsBlocks[i].Label} '{value}' passt nicht zum Gebäude-Code '{code}' des gewählten Gebäudes.");
            }
        }
    }

    private static void CheckCode(string field, string label, string? code, CatalogEnum list, bool required,
        Action<string, string, string> error, Action<string, string, string> warn)
    {
        if (code is null)
        {
            if (required)
                error(field, "required", $"{label} ist Pflicht.");
            return;
        }

        var item = list.Find(code);
        if (item is null)
        {
            error(field, "unknown", $"'{code}' ist kein {label}-Kürzel des AMEV-Katalogs.");
            return;
        }

        if (item.IsDeprecated)
            warn(field, "deprecated", $"'{code}' ist laut AMEV als „nicht mehr verwenden“ markiert.");
        else if (item.IsPlaceholder)
            warn(field, "placeholder", $"'{code}' ist eine Platzhalterkennung.");
    }

    private static void CheckNumber(string field, string label, string? code, int? number, int digits,
        Action<string, string, string> error)
    {
        var max = digits == 1 ? 9 : 99;
        if (number is null)
        {
            if (code is not null)
                error(field, "required", $"{label} fehlt.");
            return;
        }

        if (number < 1 || number > max)
            error(field, "range", $"{label} muss zwischen {1.ToString(new string('0', digits))} und {max} liegen.");
    }

    private static void CheckMediumPosition(DataPointInput input, BactwinCatalog catalog,
        Action<string, string, string> error, Action<string, string, string> warn)
    {
        if (input.Medium is null)
        {
            if (input.Position is not null)
                error("position", "withoutMedium", "Eine Position braucht ein Medium.");
            return;
        }

        var medium = catalog.Medium.Find(input.Medium);
        if (medium is null)
        {
            error("medium", "unknown", $"'{input.Medium}' ist kein Medium-Kürzel des AMEV-Katalogs.");
            return;
        }

        if (medium.IsDeprecated)
            warn("medium", "deprecated", $"'{input.Medium}' ist laut AMEV als „nicht mehr verwenden“ markiert.");

        var kind = medium.Values.GetValueOrDefault("kind");
        if (kind == BactwinCatalog.KindPattern)
        {
            error("medium", "pattern", "Die Ausrichtung [nnn] wird im Formular nicht unterstützt.");
            return;
        }

        if (kind == BactwinCatalog.KindFixed)
        {
            if (input.Position is not null && input.Position != "~")
                error("position", "fixedMedium", $"'{input.Medium}' ist ein festes Kürzel und hat keine eigene Position.");
            return;
        }

        if (input.Position is null)
            return; // composed as "~" (no position)

        var position = catalog.Position.Find(input.Position);
        if (position is null)
        {
            error("position", "unknown", $"'{input.Position}' ist keine Position des AMEV-Katalogs.");
            return;
        }

        // Decision 2026-10-28 (UC-6 9.4): every medium x position is allowed, combinations AMEV does not
        // list are flagged.
        var listed = catalog.ListedPositions(input.Medium);
        if (input.Position != "~" && !listed.Contains(input.Position))
            warn("position", "unlisted", listed.Count == 0
                ? $"AMEV listet für '{input.Medium}' keine Positionen."
                : $"AMEV listet für '{input.Medium}' nur die Positionen {string.Join(", ", listed)}.");
    }

    private static void CheckBacnet(DataPointInput input, BactwinCatalog catalog, Action<string, string, string> error)
    {
        if (input.ObjectType is null)
            error("objectType", "required", "BACnet-Objekttyp ist Pflicht.");
        else if (!catalog.ObjectType.Contains(input.ObjectType))
            error("objectType", "unknown", $"'{input.ObjectType}' ist kein Objekttyp der AMEV-Profile.");

        if (input.DeviceInstance is null)
            error("deviceInstance", "required", "Device-Instanz ist Pflicht.");
        else if (input.DeviceInstance is < 0 or > MaxInstance)
            error("deviceInstance", "range", $"Device-Instanz muss zwischen 0 und {MaxInstance} liegen.");

        if (input.ObjectInstance is null)
            error("objectInstance", "required", "Objekt-Instanz ist Pflicht.");
        else if (input.ObjectInstance is < 0 or > MaxInstance)
            error("objectInstance", "range", $"Objekt-Instanz muss zwischen 0 und {MaxInstance} liegen.");

        if (input.Erweiterung is { } extension && input.ObjectType is { } type
            && ExtensionObjectType.TryGetValue(extension, out var expected) && expected != type)
            error("objectType", "extension", $"Die Erweiterung {extension} verlangt den Objekttyp {expected}.");

        if (input.ObjectTemplate is { } template)
        {
            var item = catalog.ObjectTemplate.Find(template);
            if (item is null)
                error("objectTemplate", "unknown", $"'{template}' ist kein Objekt-Template der AMEV-Bibliothek 2.");
            else if (input.ObjectType is { } objectType && item.Values.GetValueOrDefault("objectType") is { } templateType && templateType != objectType)
                error("objectTemplate", "objectType", $"Das Template {template} ist für Objekttyp {templateType}, nicht {objectType}.");
        }
    }
}
