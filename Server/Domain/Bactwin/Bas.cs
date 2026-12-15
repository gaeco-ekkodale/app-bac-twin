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

/// <summary>A composed user addressing key: Orts-BAS, BACtwin-BAS (function part) and both together.</summary>
public sealed record ComposedBas(string OrtsBas, string FunktionsBas, string Bas);

/// <summary>
/// Composes and parses the BAS (AMEV library 1, sheet 2 "Gliederung"):
/// <code>
/// Orts-BAS                _ Gewerk _ Anlage°Teilanlage _ Baugruppe _ Medium/Position _ Aggregat _ Betriebsmittel _ BM-Funktion [_ Erweiterung]
/// ABF438_04yyzz_R0001     _ 480    _ RAR04°01          _ #####     _ RU~             _ EF~01    _ T~~01          _ MW~01       _ TL
/// </code>
/// Abbreviations are three characters padded with <c>~</c> (the catalog codes carry the padding), a
/// missing block is <c>#####</c> (<c>###</c> for medium/position), numbers have two digits (equipment
/// and function numbers one digit in the shortened BAS).
/// </summary>
public static class BasCodec
{
    public const char SubPlantSeparator = '°';
    public const string MissingCode = "###";
    public const char MissingDigit = '#';

    public static ComposedBas Compose(DataPointInput input, OperatorSpecification spec, BactwinCatalog catalog)
    {
        var orts = string.Join(spec.Separator, input.OrtsBlocks.Where(b => !string.IsNullOrEmpty(b)));

        var anlage = Cell(input.Anlage, input.AnlageNr, 2);
        if (spec.Teilanlagen)
            anlage += SubPlantSeparator + Number(input.TeilanlageNr, 2);

        var function = Cell(input.Funktion, input.FunktionNr, spec.FunctionNumberDigits);
        if (input.Erweiterung is { } extension && spec.ExtensionVariant == ExtensionVariant.Appended)
            function += extension;

        var blocks = new List<string>
        {
            GewerkText(input.Gewerk, spec.GewerkFormat, catalog),
            anlage,
            Cell(input.Baugruppe, input.BaugruppeNr, 2),
            MediumPosition(input.Medium, input.Position, catalog),
            Cell(input.Aggregat, input.AggregatNr, 2),
            Cell(input.Betriebsmittel, input.BetriebsmittelNr, spec.FunctionNumberDigits),
            function,
        };
        if (input.Erweiterung is { } ext && spec.ExtensionVariant == ExtensionVariant.Separate)
            blocks.Add(ext);

        var functionBas = string.Join(spec.Separator, blocks);
        return new ComposedBas(orts, functionBas, orts.Length == 0 ? functionBas : orts + spec.Separator + functionBas);
    }

    /// <summary>The trade as written in the BAS: cost group, VDI abbreviation or letter.</summary>
    public static string GewerkText(string? costGroup, GewerkFormat format, BactwinCatalog catalog)
    {
        if (costGroup is null)
            return format == GewerkFormat.Letter ? "#" : MissingCode;
        var item = catalog.Gewerk.Find(costGroup);
        return format switch
        {
            GewerkFormat.Vdi => item?.Values.GetValueOrDefault("vdi") ?? costGroup,
            GewerkFormat.Letter => item?.Values.GetValueOrDefault("letter") ?? costGroup,
            _ => costGroup,
        };
    }

    /// <summary>Block 4: medium + position (<c>HZV</c>, <c>RU~</c>), a fixed code (<c>SRV</c>, <c>n00</c>) or <c>###</c>.</summary>
    public static string MediumPosition(string? medium, string? position, BactwinCatalog catalog)
    {
        if (medium is null)
            return MissingCode;
        var kind = catalog.Medium.Find(medium)?.Values.GetValueOrDefault("kind");
        return kind == BactwinCatalog.KindMedium || (kind is null && medium.Length == 2)
            ? medium + (position ?? "~")
            : medium;
    }

    private static string Cell(string? code, int? number, int digits) =>
        code is null && number is null
            ? MissingCode + new string(MissingDigit, digits)
            : (code ?? MissingCode) + Number(number, digits);

    private static string Number(int? number, int digits) =>
        number is { } n ? n.ToString(new string('0', digits), CultureInfo.InvariantCulture) : new string(MissingDigit, digits);

    /// <summary>
    /// Splits a complete BAS into the form fields (UC-6 A4: prefill from a data point list; test T1).
    /// Returns null with a reason when the key does not follow the specification.
    /// </summary>
    public static DataPointInput? Parse(string bas, OperatorSpecification spec, BactwinCatalog catalog, out string? error)
    {
        error = null;
        var tokens = bas.Split(spec.Separator);
        var ortsCount = spec.OrtsBlocks.Count;
        var extensionBlock = spec.ExtensionVariant == ExtensionVariant.Separate && tokens.Length == ortsCount + 8;
        if (tokens.Length != ortsCount + 7 && !extensionBlock)
        {
            error = $"{tokens.Length} Blöcke, erwartet {ortsCount + 7} oder {ortsCount + 8} ({ortsCount} Orts-BAS + 7 Funktions-BAS + Erweiterung).";
            return null;
        }

        var f = tokens[ortsCount..];
        var gewerk = ParseGewerk(f[0], catalog);

        var anlageParts = f[1].Split(SubPlantSeparator);
        var (anlage, anlageNr) = SplitCell(anlageParts[0]);
        int? teil = anlageParts.Length > 1 ? ParseNumber(anlageParts[1]) : null;

        var (baugruppe, baugruppeNr) = SplitCell(f[2]);
        var (medium, position) = SplitMediumPosition(f[3], catalog);
        var (aggregat, aggregatNr) = SplitCell(f[4]);
        var (betriebsmittel, betriebsmittelNr) = SplitCell(f[5]);

        var functionText = f[6];
        string? extension = extensionBlock ? f[7] : null;
        if (spec.ExtensionVariant == ExtensionVariant.Appended)
        {
            var known = catalog.Erweiterung.Items.FirstOrDefault(e => functionText.Length > 3 && functionText.EndsWith(e.Code, StringComparison.Ordinal));
            if (known is not null)
            {
                extension = known.Code;
                functionText = functionText[..^known.Code.Length];
            }
        }
        var (funktion, funktionNr) = SplitCell(functionText);

        return new DataPointInput
        {
            OrtsBlocks = [.. tokens[..ortsCount]],
            Gewerk = gewerk,
            Anlage = anlage,
            AnlageNr = anlageNr,
            TeilanlageNr = teil,
            Baugruppe = baugruppe,
            BaugruppeNr = baugruppeNr,
            Medium = medium,
            Position = position,
            Aggregat = aggregat,
            AggregatNr = aggregatNr,
            Betriebsmittel = betriebsmittel,
            BetriebsmittelNr = betriebsmittelNr,
            Funktion = funktion,
            FunktionNr = funktionNr,
            Erweiterung = extension,
        };
    }

    private static string? ParseGewerk(string text, BactwinCatalog catalog)
    {
        if (text.Trim(MissingDigit).Length == 0)
            return null;
        if (catalog.Gewerk.Contains(text))
            return text;
        return catalog.Gewerk.Items.FirstOrDefault(i => i.Values.GetValueOrDefault("vdi") == text || i.Values.GetValueOrDefault("letter") == text)?.Code
               ?? text;
    }

    public static (string? Code, int? Number) SplitCell(string text)
    {
        if (text.Length <= 3)
            return (text == MissingCode || text.Length == 0 ? null : text, null);
        var code = text[..3];
        return (code == MissingCode ? null : code, ParseNumber(text[3..]));
    }

    private static int? ParseNumber(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    public static (string? Medium, string? Position) SplitMediumPosition(string text, BactwinCatalog catalog)
    {
        if (text == MissingCode)
            return (null, null);
        if (catalog.Medium.Find(text) is { } fixedCode && fixedCode.Values.GetValueOrDefault("kind") != BactwinCatalog.KindMedium)
            return (text, null);
        return text.Length == 3 ? (text[..2], text[2..]) : (text, null);
    }
}
