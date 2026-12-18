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
using Gaeco.BacTwin.Domain.Graph;

namespace Gaeco.BacTwin.Domain.Import;

/// <summary>How a place of the list was resolved to a node of the building.</summary>
public enum PlaceMatch
{
    /// <summary>Chosen by the user.</summary>
    Manual,
    /// <summary>A space with the same name as the room.</summary>
    Space,
    /// <summary>A storey with the same name or level.</summary>
    Storey,
    /// <summary>Nothing fits: the IFC building.</summary>
    Building,
    /// <summary>The building has no IFC model to hang data points at.</summary>
    None,
}

public sealed record PlaceTarget(Guid Id, string? Name, string ClassificationIdentifier, string? StoreyName);

public sealed record PlaceResolution(PlaceTarget? Target, PlaceMatch Match);

/// <summary>
/// Finds the node of the building tree a place of the AKS list belongs to: room -> space by name,
/// otherwise storey by name or level (<c>U02</c> = 2nd basement, <c>6.OG</c>, <c>EG</c>), otherwise the IFC building.
/// </summary>
public static partial class PlaceMatcher
{
    public static IReadOnlyList<PlaceTarget> Targets(BuildingTree tree, GraphVocabulary vocabulary) =>
    [
        .. tree.IfcBuildings.Select(b => new PlaceTarget(b.Id, b.Name, vocabulary.IfcBuildingClass, null)),
        .. tree.Storeys.SelectMany(s => s.Spaces.Select(sp => new PlaceTarget(sp.Id, sp.Name, vocabulary.SpaceClass, s.Name))
            .Prepend(new PlaceTarget(s.Id, s.Name, vocabulary.StoreyClass, s.Name))),
    ];

    public static PlaceResolution Resolve(AksPlace place, BuildingTree tree, GraphVocabulary vocabulary)
    {
        if (place.Room is { } room)
        {
            var key = Key(room);
            foreach (var storey in tree.Storeys)
                if (storey.Spaces.FirstOrDefault(sp => sp.Name is not null && Key(sp.Name) == key) is { } space)
                    return new(new PlaceTarget(space.Id, space.Name, vocabulary.SpaceClass, storey.Name), PlaceMatch.Space);
        }

        if (place.Storey is { } storeyText)
        {
            var key = Key(storeyText);
            var level = Level(storeyText);
            var storey = tree.Storeys.FirstOrDefault(s => s.Name is not null && Key(s.Name) == key)
                         ?? (level is null ? null : tree.Storeys.FirstOrDefault(s => Level(s.Name) == level));
            if (storey is not null)
                return new(new PlaceTarget(storey.Id, storey.Name, vocabulary.StoreyClass, storey.Name), PlaceMatch.Storey);
        }

        return tree.IfcBuildings.Count > 0
            ? new(new PlaceTarget(tree.IfcBuildings[0].Id, tree.IfcBuildings[0].Name, vocabulary.IfcBuildingClass, null), PlaceMatch.Building)
            : new(null, PlaceMatch.None);
    }

    /// <summary>Storey level of a name: <c>U02</c>/<c>2.UG</c> -> -2, <c>EG</c> -> 0, <c>6.OG</c>/<c>OG6</c> -> 6, <c>Ebene -2</c> -> -2.</summary>
    public static int? Level(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var text = name.Trim().ToUpperInvariant();
        Match m;
        if ((m = Basement().Match(text)).Success || (m = BasementPrefix().Match(text)).Success)
            return -int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        if (text is "UG" or "KG")
            return -1;
        if (text is "EG" || text.StartsWith("ERDGESCHOSS", StringComparison.Ordinal))
            return 0;
        if ((m = Upper().Match(text)).Success || (m = UpperPrefix().Match(text)).Success)
            return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        return (m = Signed().Match(text)).Success ? int.Parse(m.Value, CultureInfo.InvariantCulture) : null;
    }

    private static string Key(string name) => new([.. name.ToUpperInvariant().Where(char.IsLetterOrDigit)]);

    [GeneratedRegex(@"(\d+)\s*\.?\s*(UG|UNTERGESCHOSS)")]
    private static partial Regex Basement();

    [GeneratedRegex(@"^U(\d+)$")]
    private static partial Regex BasementPrefix();

    [GeneratedRegex(@"(\d+)\s*\.?\s*(OG|OBERGESCHOSS)")]
    private static partial Regex Upper();

    [GeneratedRegex(@"^OG\s*(\d+)$")]
    private static partial Regex UpperPrefix();

    [GeneratedRegex(@"-?\d+")]
    private static partial Regex Signed();
}
