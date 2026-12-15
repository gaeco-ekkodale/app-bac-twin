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

/// <summary>T1 (UC-6 10.2): the BAS of AMEV library 1, sheet 4.1 are split and composed again unchanged.</summary>
public class BasCodecTests
{
    private static readonly BactwinCatalog Catalog = BactwinCatalog.Default;
    private static readonly OperatorSpecification Spec = OperatorSpecification.AmevExample();

    /// <summary>Complete keys of sheet 4.1 (rows with "xx" are unfinished numbers in the AMEV example itself).</summary>
    public static IEnumerable<object[]> SheetKeys() =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "TestData", "amev-bibliothek1-blatt-4.1.tsv"))
            .Select(l => l.Split('\t')[0])
            .Where(k => k.Length is 60 or 63 && !k.Contains("xx"))
            .Distinct()
            .Select(k => new object[] { k });

    [Fact]
    public void SheetHasEnoughExamples() => SheetKeys().Count().ShouldBeGreaterThan(100);

    [Theory]
    [MemberData(nameof(SheetKeys))]
    public void SheetKey_RoundTrips(string bas)
    {
        var input = BasCodec.Parse(bas, Spec, Catalog, out var error);

        error.ShouldBeNull();
        BasCodec.Compose(input!, Spec, Catalog).Bas.ShouldBe(bas);
    }

    [Fact]
    public void Parse_SplitsEveryBlock()
    {
        var input = BasCodec.Parse("ABF438_04yyzz_R0001_480_RAR04°01_#####_RU~_EF~01_PAE01_RM~01_TL", Spec, Catalog, out _)!;

        input.OrtsBlocks.ShouldBe(["ABF438", "04yyzz", "R0001"]);
        input.Gewerk.ShouldBe("480");
        (input.Anlage, input.AnlageNr, input.TeilanlageNr).ShouldBe(("RAR", 4, 1));
        (input.Baugruppe, input.BaugruppeNr).ShouldBe((null, null));
        (input.Medium, input.Position).ShouldBe(("RU", "~"));
        (input.Aggregat, input.AggregatNr).ShouldBe(("EF~", 1));
        (input.Betriebsmittel, input.BetriebsmittelNr).ShouldBe(("PAE", 1));
        (input.Funktion, input.FunktionNr).ShouldBe(("RM~", 1));
        input.Erweiterung.ShouldBe("TL");
    }

    [Fact]
    public void Compose_TheAmevExampleHas63Characters()
    {
        var bas = BasCodec.Compose(Example(), Spec, Catalog);

        bas.OrtsBas.ShouldBe("ABF438_04yyzz_R0001");
        bas.FunktionsBas.ShouldBe("480_RAR04°01_#####_RU~_EF~01_PAE01_RM~01_TL");
        bas.Bas.Length.ShouldBe(63); // UC-6 2.6: "Gesamt-BAS im Beispiel: 63 Stellen"
    }

    [Fact]
    public void Compose_FixedMediumCode_HasNoPosition() =>
        BasCodec.MediumPosition("n00", null, Catalog).ShouldBe("n00");

    [Fact]
    public void Compose_ShortenedVariant_LetterAndOneDigitNumbers()
    {
        var spec = Spec with { GewerkFormat = GewerkFormat.Letter, FunctionNumberDigits = 1, Teilanlagen = false, ExtensionVariant = ExtensionVariant.Appended };
        var input = Example() with { OrtsBlocks = [], Gewerk = "420", Anlage = "VBA", AnlageNr = 1, Medium = "HZ", Position = "V", Aggregat = null, AggregatNr = null, Betriebsmittel = "T~~", BetriebsmittelNr = 1, Funktion = "MW~", FunktionNr = 1, TeilanlageNr = null };

        // AMEV library 1, sheet 2, example 2 (with a medium/position instead of the missing assembly)
        BasCodec.Compose(input, spec, Catalog).Bas.ShouldBe("H_VBA01_#####_HZV_#####_T~~1_MW~1TL");
    }

    [Fact]
    public void Parse_WrongBlockCount_SaysWhy()
    {
        BasCodec.Parse("480_RAR04", Spec, Catalog, out var error).ShouldBeNull();
        error.ShouldNotBeNull();
    }

    public static DataPointInput Example() => new()
    {
        OrtsBlocks = ["ABF438", "04yyzz", "R0001"],
        Gewerk = "480",
        Anlage = "RAR",
        AnlageNr = 4,
        TeilanlageNr = 1,
        Medium = "RU",
        Position = "~",
        Aggregat = "EF~",
        AggregatNr = 1,
        Betriebsmittel = "PAE",
        BetriebsmittelNr = 1,
        Funktion = "RM~",
        FunktionNr = 1,
        Erweiterung = "TL",
        ObjectType = "TL",
        DeviceInstance = 438101,
        ObjectInstance = 17,
        ObjectTemplate = "TL_AN_C_AMEV1",
    };
}
