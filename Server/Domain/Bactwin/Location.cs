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
using System.Text;
using System.Text.RegularExpressions;

namespace Gaeco.BacTwin.Domain.Bactwin;

/// <summary>One node of the parent chain.</summary>
public sealed record LocationNode(Guid Id, string ClassificationIdentifier, string Classification, string? Name);

/// <summary>
/// The parent chain of a selected building object, as far as the graph knows it (UC-6 2.9):
/// <c>ibpdi:Portfolio -&gt; ibpdi:Building -&gt; IfcBuilding -&gt; IfcBuildingStorey -&gt; IfcSpace -&gt; element</c>.
/// These values are not BAS-conform; they are only the starting point of the Orts-BAS.
/// </summary>
public sealed record LocationChain
{
    public required LocationNode Target { get; init; }

    public LocationNode? Portfolio { get; init; }

    public string? PortfolioName { get; init; }

    public LocationNode? Building { get; init; }

    /// <summary><c>ibpdi:Building/BuildingCode</c>.</summary>
    public string? BuildingCode { get; init; }

    public LocationNode? IfcBuilding { get; init; }

    public LocationNode? Storey { get; init; }

    public LocationNode? Space { get; init; }

    public LocationNode? Element { get; init; }

    /// <summary>The key of the operator specification that applies: the portfolio node id, or the default.</summary>
    public string PortfolioKey => Portfolio?.Id.ToString() ?? OperatorSpecification.DefaultKey;
}

/// <summary>One prefilled Orts-BAS block: the graph value it came from and the proposal derived from it.</summary>
public sealed record OrtsSuggestion(string Label, string? Source, string? Value);

/// <summary>
/// Turns the parent chain into a proposal for every Orts-BAS block of the operator specification.
/// The user reshapes it in the form; nothing is written back to the location nodes.
/// </summary>
public static partial class OrtsBasSuggester
{
    public static IReadOnlyList<OrtsSuggestion> Suggest(LocationChain chain, OperatorSpecification spec) =>
        [.. spec.OrtsBlocks.Select(block =>
        {
            var (source, raw) = block.Source switch
            {
                OrtsSource.Portfolio => ("Portfolio", chain.PortfolioName),
                OrtsSource.BuildingCode => chain.BuildingCode is { Length: > 0 } code
                    ? ("Gebäude-Code", code)
                    : ("Gebäudename", chain.Building?.Name ?? chain.IfcBuilding?.Name),
                OrtsSource.Storey => ("Geschoss", StoreyCode(chain.Storey?.Name)),
                OrtsSource.Space => ("Raum", chain.Space?.Name),
                OrtsSource.StoreySpace => ("Geschoss + Raum", StoreySpace(chain)),
                _ => ((string?)null, block.Default),
            };
            var display = block.Source switch
            {
                OrtsSource.StoreySpace => string.Join(" / ", new[] { chain.Storey?.Name, chain.Space?.Name }.Where(n => n is not null)),
                OrtsSource.Storey => chain.Storey?.Name,
                _ => raw,
            };
            return new OrtsSuggestion(block.Label, source is null ? null : $"{source}: {display}", raw is null ? null : Sanitize(raw, block));
        })];

    /// <summary>
    /// The value as a block allows it: transliterated umlauts, only the allowed characters, upper case
    /// when lower case is not allowed, cut to the maximum length.
    /// </summary>
    public static string Sanitize(string value, OrtsBlock block)
    {
        var text = value.Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss")
            .Replace("Ä", "Ae").Replace("Ö", "Oe").Replace("Ü", "Ue");
        if (!block.Characters.Contains("a-z", StringComparison.Ordinal))
            text = text.ToUpperInvariant();
        var allowed = new Regex($"[{block.Characters}]");
        var result = new StringBuilder();
        foreach (var ch in text)
            if (allowed.IsMatch(ch.ToString()))
                result.Append(ch);
        var s = result.ToString();
        return s.Length > block.MaxLength ? s[..block.MaxLength] : s;
    }

    /// <summary>"Ebene 0" -> "00", "4.OG" -> "04", "Ebene -1" -> "U1"; otherwise the name.</summary>
    public static string? StoreyCode(string? storeyName)
    {
        if (storeyName is null)
            return null;
        var match = SignedNumber().Match(storeyName);
        if (!match.Success)
            return storeyName;
        var n = int.Parse(match.Value, CultureInfo.InvariantCulture);
        return n < 0 ? "U" + (-n).ToString(CultureInfo.InvariantCulture) : n.ToString("00", CultureInfo.InvariantCulture);
    }

    /// <summary>Storey code (2) + room (4, numeric names zero-padded), like AMEV <c>04yyzz</c>.</summary>
    private static string? StoreySpace(LocationChain chain)
    {
        var storey = StoreyCode(chain.Storey?.Name);
        var space = chain.Space?.Name;
        if (space is not null && int.TryParse(space, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            space = number.ToString("0000", CultureInfo.InvariantCulture);
        if (storey is null && space is null)
            return null;
        return (storey ?? "00") + (space ?? string.Empty);
    }

    [GeneratedRegex(@"-?\d+")]
    private static partial Regex SignedNumber();
}
