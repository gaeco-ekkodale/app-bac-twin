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
using System.Text.RegularExpressions;
using Gaeco.BacTwin.Domain.Bactwin;

namespace Gaeco.BacTwin.Domain.Import;

/// <summary>One row of a sheet: its number in the sheet (header = 1) and the cell texts by header.</summary>
public sealed record SheetRow(int Number, IReadOnlyDictionary<string, string?> Cells);

/// <summary>Where a row of the AKS list says the data point sits: storey (level 6) and area/room (level 8).</summary>
public sealed record AksPlace(string? Storey, string? StoreyDescription, string? Room, string? RoomDescription)
{
    public string Key => $"{Storey ?? "–"} / {Room ?? "–"}";
}

/// <summary>A row of the AKS list read as a data point: the BACtwin blocks, the BACnet object and the place.</summary>
public sealed record AksRow(
    int Number,
    AksPlace Place,
    string? InformationSource,
    string? SourceBas,
    DataPointInput Input,
    IReadOnlyList<Issue> Notes);

/// <summary>
/// The columns of an AKS list export (e.g. EPLAN "Export_AKS_Liste"): levels 1-15 with
/// <c>Level{n}_..._Bezeichnung</c> and <c>..._Beschreibung</c>, then the BACnet columns
/// (<c>BAC Object Type Short</c>, <c>BAC Object Template ID</c>, <c>BAC Description [28] (konfigurierbar)</c>).
/// Headers are matched loosely (case, blanks, umlaut encoding).
/// </summary>
public sealed partial class AksColumns
{
    // AKS level -> meaning (EPLAN export V01, AMEV BACtwin order).
    public const int InformationSourceLevel = 2; // Automationsschwerpunkt, e.g. ASP01
    public const int GewerkLevel = 3;            // 410, 420, ...
    public const int AnlageLevel = 4;            // ENT01
    public const int TeilanlageLevel = 5;        // ## / ##01
    public const int StoreyLevel = 6;            // U02, 6.OG
    public const int RoomLevel = 8;              // U02-00-001
    public const int BaugruppeLevel = 10;
    public const int MediumLevel = 11;
    public const int AggregatLevel = 12;
    public const int BetriebsmittelLevel = 13;
    public const int FunktionLevel = 14;
    public const int ErweiterungLevel = 15;

    private static readonly int[] RequiredLevels = [GewerkLevel, AnlageLevel, FunktionLevel];

    private readonly Dictionary<int, string> _code = [];
    private readonly Dictionary<int, string> _description = [];

    public string? ObjectType { get; private set; }

    public string? ObjectTemplate { get; private set; }

    public string? Description { get; private set; }

    public string? ObjectIdentifier { get; private set; }

    public string? SourceBas { get; private set; }

    /// <summary>The required columns the sheet lacks (empty: the sheet can be imported).</summary>
    public IReadOnlyList<string> Missing { get; private set; } = [];

    public string? Code(int level) => _code.GetValueOrDefault(level);

    public string? DescriptionOf(int level) => _description.GetValueOrDefault(level);

    public static AksColumns Resolve(IEnumerable<string> headers)
    {
        var columns = new AksColumns();
        foreach (var header in headers)
        {
            var key = Normalize(header);
            var level = LevelPrefix().Match(key);
            if (level.Success)
            {
                var n = int.Parse(level.Groups[1].Value, CultureInfo.InvariantCulture);
                if (key.Contains("beschreibung", StringComparison.Ordinal))
                    columns._description.TryAdd(n, header);
                else if (key.Contains("bezeichnung", StringComparison.Ordinal) || !columns._code.ContainsKey(n))
                    columns._code[n] = header;
                continue;
            }

            if (key == "bacobjecttypeshort")
                columns.ObjectType ??= header;
            else if (key.StartsWith("bacobjecttemplateid", StringComparison.Ordinal))
                columns.ObjectTemplate ??= header;
            else if (key.StartsWith("bacdescription[28](konfigurierbar)", StringComparison.Ordinal))
                columns.Description = header;
            else if (key.StartsWith("bacdescription[28]", StringComparison.Ordinal))
                columns.Description ??= header;
            else if (key.StartsWith("bacobjectidentif", StringComparison.Ordinal))
                columns.ObjectIdentifier ??= header;
            else if (key.Contains("basamevbactwin", StringComparison.Ordinal))
                columns.SourceBas ??= header;
        }

        var missing = RequiredLevels.Where(l => !columns._code.ContainsKey(l)).Select(l => $"Level{l}_…_Bezeichnung").ToList();
        if (columns.ObjectType is null)
            missing.Add("BAC Object Type Short");
        columns.Missing = missing;
        return columns;
    }

    private static string Normalize(string header) =>
        new([.. header.ToLowerInvariant().Where(c => !char.IsWhiteSpace(c))]);

    [GeneratedRegex(@"^level(\d+)_")]
    private static partial Regex LevelPrefix();
}

public static partial class AksMapper
{
    /// <summary>
    /// Reads one row. The Orts-BAS and the BACnet address are not part of the list: the import derives the
    /// Orts-BAS from the place in the graph and assigns the object instances. What the mapping had to
    /// complete is returned as warnings (code <c>import</c>).
    /// </summary>
    public static AksRow Map(SheetRow row, AksColumns columns, BactwinCatalog catalog)
    {
        var notes = new List<Issue>();
        string? Text(string? header) => header is null ? null : Value(row.Cells.GetValueOrDefault(header));
        string? Level(int level) => Text(columns.Code(level));

        (string? Code, int? Number) Cell(string field, string label, int level)
        {
            var text = Level(level);
            if (text is null)
                return (null, null);
            var (code, number) = BasCodec.SplitCell(text);
            if (code is not null && number is null)
            {
                notes.Add(new Issue(field + "Nr", IssueSeverity.Warning, "import",
                    $"{label} '{text}' ohne Nummer in der Liste – als {code}01 übernommen."));
                number = 1;
            }
            return (code, number);
        }

        var (anlage, anlageNr) = Cell("anlage", "Anlage", AksColumns.AnlageLevel);
        var (baugruppe, baugruppeNr) = Cell("baugruppe", "Baugruppe", AksColumns.BaugruppeLevel);
        var (aggregat, aggregatNr) = Cell("aggregat", "Aggregat", AksColumns.AggregatLevel);
        var (betriebsmittel, betriebsmittelNr) = Cell("betriebsmittel", "Betriebsmittel", AksColumns.BetriebsmittelLevel);
        var (funktion, funktionNr) = Cell("funktion", "BM-Funktion", AksColumns.FunktionLevel);

        string? medium = null, position = null;
        if (Level(AksColumns.MediumLevel) is { } mediumText)
        {
            (medium, position) = BasCodec.SplitMediumPosition(mediumText, catalog);
            if (position == "~")
                position = null;
        }

        // "##" = no sub-plant given -> 00 (Gesamtanlage); "##01" -> 01.
        var teilText = row.Cells.GetValueOrDefault(columns.Code(AksColumns.TeilanlageLevel) ?? string.Empty)?.Trim();
        int? teilanlage = teilText is null ? null : 0;
        if (teilText is not null && int.TryParse(teilText.TrimStart('#'), NumberStyles.None, CultureInfo.InvariantCulture, out var teil))
            teilanlage = teil;

        var input = new DataPointInput
        {
            Gewerk = Level(AksColumns.GewerkLevel),
            Anlage = anlage,
            AnlageNr = anlageNr,
            TeilanlageNr = teilanlage,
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
            Erweiterung = Level(AksColumns.ErweiterungLevel),
            ObjectType = Text(columns.ObjectType),
            ObjectInstance = Instance(Text(columns.ObjectIdentifier)),
            ObjectTemplate = Text(columns.ObjectTemplate),
            Description = Text(columns.Description),
        };

        var place = new AksPlace(
            Level(AksColumns.StoreyLevel),
            Text(columns.DescriptionOf(AksColumns.StoreyLevel)),
            Level(AksColumns.RoomLevel),
            Text(columns.DescriptionOf(AksColumns.RoomLevel)));

        return new AksRow(row.Number, place, Level(AksColumns.InformationSourceLevel),
            Text(columns.SourceBas)?.TrimEnd('_'), input, notes);
    }

    /// <summary>
    /// A location block taken from the list when the graph has nothing for it (the place is not modelled):
    /// storey code (<c>U2</c>, <c>06</c>) + room number (last number of the area code, 4 digits),
    /// e.g. <c>U02</c> / <c>U02-00-001</c> -> <c>U20001</c>, following AMEV <c>04yyzz</c>.
    /// </summary>
    public static string? PlaceCode(AksPlace place, OrtsSource source)
    {
        var level = PlaceMatcher.Level(place.Storey);
        var storey = level is null ? place.Storey : level < 0
            ? "U" + (-level.Value).ToString(CultureInfo.InvariantCulture)
            : level.Value.ToString("00", CultureInfo.InvariantCulture);
        var number = place.Room is null ? null : TrailingNumber().Match(place.Room) is { Success: true } m
            ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture).ToString("0000", CultureInfo.InvariantCulture)
            : null;
        return source switch
        {
            OrtsSource.Storey => storey,
            OrtsSource.Space => number ?? place.Room,
            OrtsSource.StoreySpace when storey is null && number is null => null,
            OrtsSource.StoreySpace => (storey ?? "00") + (number ?? string.Empty),
            _ => null,
        };
    }

    /// <summary>Trimmed text; null for empty cells and AKS placeholders (<c>#####</c>, <c>###-##-###</c>).</summary>
    public static string? Value(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var value = text.Trim();
        return value.All(c => c is '#' or '-' or '_' or '.' or '~') ? null : value;
    }

    /// <summary>The instance number of an object identifier such as <c>AI:12</c>, <c>analog-input,12</c> or <c>12</c>.</summary>
    public static long? Instance(string? identifier)
    {
        if (identifier is null)
            return null;
        var match = TrailingNumber().Match(identifier);
        return match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    [GeneratedRegex(@"(\d+)\s*$")]
    private static partial Regex TrailingNumber();
}
