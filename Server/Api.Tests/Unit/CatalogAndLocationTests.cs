// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Domain.Bactwin;

namespace Gaeco.BacTwin.Api.Tests.Unit;

public class CatalogAndLocationTests
{
    private static readonly BactwinCatalog Catalog = BactwinCatalog.Default;

    [Fact]
    public void Catalog_HasTheAmevCounts()
    {
        // ontology/README.md: expected output of the extractor for BACtwin 2026.
        Catalog.Gewerk.Items.Count.ShouldBe(12);
        Catalog.Anlage.Items.Count.ShouldBe(62);
        Catalog.Baugruppe.Items.Count.ShouldBe(248);
        Catalog.Medium.Items.Count.ShouldBe(96);
        Catalog.Position.Items.Count.ShouldBe(19);
        Catalog.Aggregat.Items.Count.ShouldBe(189);
        Catalog.Betriebsmittel.Items.Count.ShouldBe(192);
        Catalog.Funktion.Items.Count.ShouldBe(188);
        Catalog.Erweiterung.Items.Count.ShouldBe(3);
        Catalog.ObjectType.Items.Count.ShouldBe(17);
        Catalog.ObjectTemplate.Items.Count.ShouldBe(336);
        Catalog.Combinations.Count.ShouldBe(84);
        Catalog.Version.ShouldBe("BACtwin 2026 AMEV1.2");
    }

    [Fact]
    public void Catalog_KnowsStatusAndListedPositions()
    {
        Catalog.Baugruppe.Find("GBG")!.IsDeprecated.ShouldBeTrue();
        Catalog.ListedPositions("HZ").ShouldBe(["I", "R", "V", "X"]);
        Catalog.Gewerk.Find("480")!.Values["letter"].ShouldBe("A");
    }

    private static LocationChain Chain(string? storey, string? space, string? code = "1") => new()
    {
        Target = new LocationNode(Guid.NewGuid(), "x", "IfcSpace", space),
        Building = new LocationNode(Guid.NewGuid(), "b", "Building", "ekkodale Headquarter"),
        BuildingCode = code,
        Storey = storey is null ? null : new LocationNode(Guid.NewGuid(), "s", "IfcBuildingStorey", storey),
        Space = space is null ? null : new LocationNode(Guid.NewGuid(), "r", "IfcSpace", space),
    };

    [Fact]
    public void Suggestion_FollowsTheAmevPattern()
    {
        var suggestions = OrtsBasSuggester.Suggest(Chain("Ebene 0", "1"), OperatorSpecification.AmevExample());

        suggestions.Select(s => s.Value).ShouldBe(["1", "000001", "R0001"]);
        suggestions[1].Source.ShouldBe("Geschoss + Raum: Ebene 0 / 1");
    }

    [Theory]
    [InlineData("Ebene 0", "00")]
    [InlineData("4.OG", "04")]
    [InlineData("Ebene -1", "U1")]
    [InlineData("Dach", "Dach")]
    public void StoreyCode_FromTheStoreyName(string name, string code) =>
        OrtsBasSuggester.StoreyCode(name).ShouldBe(code);

    [Fact]
    public void Suggestion_WithoutBuildingCode_UsesTheNameCutToTheBlock()
    {
        var suggestions = OrtsBasSuggester.Suggest(Chain("Ebene 1", "EG.001", code: null), OperatorSpecification.AmevExample());

        suggestions[0].Value.ShouldBe("ekkoda");
        suggestions[1].Value.ShouldBe("01EG00"); // "." is not allowed, cut to 6
    }

    [Fact]
    public void Sanitize_TransliteratesUmlauts() =>
        OrtsBasSuggester.Sanitize("Büro", new OrtsBlock { MaxLength = 6, Characters = "A-Z0-9" }).ShouldBe("BUERO");
}
