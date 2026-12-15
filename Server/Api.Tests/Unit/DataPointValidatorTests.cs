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

/// <summary>The checks of UC-6 2.10 (T2) - one test per check, each with an invalid example.</summary>
public class DataPointValidatorTests
{
    private static readonly BactwinCatalog Catalog = BactwinCatalog.Default;
    private static readonly OperatorSpecification Spec = OperatorSpecification.AmevExample();

    private static ValidationResult Check(DataPointInput input, IReadOnlyCollection<(Guid, IReadOnlyDictionary<string, string>)>? others = null,
        LocationChain? location = null, Guid? edited = null, OperatorSpecification? spec = null)
    {
        var bas = BasCodec.Compose(input, spec ?? Spec, Catalog);
        return DataPointValidator.Validate(input, spec ?? Spec, Catalog,
            new ValidationContext(BactwinVocabulary.NodeId(bas.Bas), edited, others ?? [], location));
    }

    private static Issue Single(ValidationResult result, string field, IssueSeverity severity = IssueSeverity.Error) =>
        result.Issues.Where(i => i.Field == field && i.Severity == severity).ShouldHaveSingleItem();

    [Fact]
    public void AmevExample_IsValid()
    {
        var result = Check(BasCodecTests.Example());

        result.Issues.Where(i => i.Severity == IssueSeverity.Error).ShouldBeEmpty();
        result.Bas.Bas.ShouldBe("ABF438_04yyzz_R0001_480_RAR04°01_#####_RU~_EF~01_PAE01_RM~01_TL");
    }

    [Fact]
    public void UnknownAbbreviation_IsAnError() =>
        Single(Check(BasCodecTests.Example() with { Funktion = "XY~" }), "funktion").Code.ShouldBe("unknown");

    [Fact]
    public void DeprecatedAbbreviation_IsOnlyAWarning()
    {
        // GBG is used by the AMEV example itself although marked "nicht mehr verwenden" (UC-6 2.7).
        var result = Check(BasCodecTests.Example() with { Baugruppe = "GBG", BaugruppeNr = 1 });

        Single(result, "baugruppe", IssueSeverity.Warning).Code.ShouldBe("deprecated");
        result.HasErrors.ShouldBeFalse();
    }

    [Fact]
    public void RequiredBlocks_AreErrors()
    {
        var result = Check(BasCodecTests.Example() with { Gewerk = null, Anlage = null, AnlageNr = null, Funktion = null, FunktionNr = null });

        result.Issues.Where(i => i.Code == "required").Select(i => i.Field).ShouldBe(["gewerk", "anlage", "funktion"], ignoreOrder: true);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void NumberOutOfRange_IsAnError(int number) =>
        Single(Check(BasCodecTests.Example() with { AnlageNr = number }), "anlageNr").Code.ShouldBe("range");

    [Fact]
    public void ShortenedNumbering_AllowsOnlyOneDigit() =>
        Single(Check(BasCodecTests.Example() with { FunktionNr = 12 }, spec: Spec with { FunctionNumberDigits = 1 }), "funktionNr").Code.ShouldBe("range");

    [Fact]
    public void MissingSubPlant_WhenTheSpecificationAsksForIt_IsAnError() =>
        Single(Check(BasCodecTests.Example() with { TeilanlageNr = null }), "teilanlageNr").Code.ShouldBe("required");

    [Fact]
    public void UnlistedMediumPosition_IsAWarning()
    {
        // HZ lists I, R, V, X - "Boden" is not among them (decision 2026-10-28: allowed with warning).
        var result = Check(BasCodecTests.Example() with { Medium = "HZ", Position = "B" });

        Single(result, "position", IssueSeverity.Warning).Code.ShouldBe("unlisted");
        result.HasErrors.ShouldBeFalse();
    }

    [Fact]
    public void FixedMediumWithPosition_IsAnError() =>
        Single(Check(BasCodecTests.Example() with { Medium = "SRV", Position = "V" }), "position").Code.ShouldBe("fixedMedium");

    [Fact]
    public void OrtsBas_TooLongForTheBlock_IsAnError() =>
        Single(Check(BasCodecTests.Example() with { OrtsBlocks = ["ABF4381", "04yyzz", "R0001"] }), "ortsBlocks.0").Code.ShouldBe("length");

    [Fact]
    public void FreeTexts_BeyondTheLimit_AreErrors()
    {
        var text = new string('x', DataPointValidator.MaxTextLength + 1);
        var result = Check(BasCodecTests.Example() with { Description = text, Endpoint = text });

        Single(result, "description").Code.ShouldBe("length");
        Single(result, "endpoint").Code.ShouldBe("length");
    }

    [Fact]
    public void OrtsBas_WithSeparatorOrSpecialCharacters_IsAnError()
    {
        Single(Check(BasCodecTests.Example() with { OrtsBlocks = ["AB_F", "04yyzz", "R0001"] }), "ortsBlocks.0").Code.ShouldBe("separator");
        Single(Check(BasCodecTests.Example() with { OrtsBlocks = ["ABF", "Raum 1", "R0001"] }), "ortsBlocks.1").Code.ShouldBe("characters");
    }

    [Fact]
    public void OrtsBas_MissingRequiredBlock_IsAnError() =>
        Single(Check(BasCodecTests.Example() with { OrtsBlocks = ["ABF438", null, "R0001"] }), "ortsBlocks.1").Code.ShouldBe("required");

    [Fact]
    public void OrtsBas_NotMatchingTheBuildingCode_IsAWarning()
    {
        var location = new LocationChain
        {
            Target = new LocationNode(Guid.NewGuid(), "x", "IfcSpace", "1"),
            BuildingCode = "HQ1",
        };

        Single(Check(BasCodecTests.Example(), location: location), "ortsBlocks.0", IssueSeverity.Warning).Code.ShouldBe("location");
        Check(BasCodecTests.Example() with { OrtsBlocks = ["HQ1", "04yyzz", "R0001"] }, location: location)
            .Issues.ShouldNotContain(i => i.Code == "location");
    }

    [Fact]
    public void TotalLength_Above64_IsAnError() =>
        Single(Check(BasCodecTests.Example(), spec: Spec with { MaxTotalLength = 60 }), "bas").Code.ShouldBe("length");

    [Fact]
    public void BasUsedByAnotherDataPoint_IsAnError()
    {
        var bas = BasCodec.Compose(BasCodecTests.Example(), Spec, Catalog).Bas;
        var other = (Guid.NewGuid(), (IReadOnlyDictionary<string, string>)new Dictionary<string, string> { [BactwinVocabulary.Bas] = bas });

        Single(Check(BasCodecTests.Example(), [other]), "bas").Code.ShouldBe("duplicate");
    }

    [Fact]
    public void SavingTheSameDataPointAgain_IsNoDuplicate()
    {
        var bas = BasCodec.Compose(BasCodecTests.Example(), Spec, Catalog).Bas;
        var id = BactwinVocabulary.NodeId(bas);
        var self = (id, (IReadOnlyDictionary<string, string>)new Dictionary<string, string> { [BactwinVocabulary.Bas] = bas });

        Check(BasCodecTests.Example(), [self], edited: id).HasErrors.ShouldBeFalse();
    }

    [Fact]
    public void BacnetAddressUsedByAnotherDataPoint_IsAnError()
    {
        var other = (Guid.NewGuid(), (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
        {
            [BactwinVocabulary.Bas] = "other",
            [BactwinVocabulary.DeviceInstance] = "438101",
            [BactwinVocabulary.ObjectType] = "TL",
            [BactwinVocabulary.ObjectInstance] = "17",
        });

        Single(Check(BasCodecTests.Example(), [other]), "objectInstance").Code.ShouldBe("duplicate");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4194303)]
    public void BacnetInstanceOutOfRange_IsAnError(long instance)
    {
        Single(Check(BasCodecTests.Example() with { DeviceInstance = instance }), "deviceInstance").Code.ShouldBe("range");
        Single(Check(BasCodecTests.Example() with { ObjectInstance = instance }), "objectInstance").Code.ShouldBe("range");
    }

    [Theory]
    [InlineData("TL", "AI")]
    [InlineData("EE", "BI")]
    [InlineData("ZP", "TL")]
    public void Extension_RequiresItsObjectType(string extension, string objectType) =>
        Check(BasCodecTests.Example() with { Erweiterung = extension, ObjectType = objectType, ObjectTemplate = null })
            .Issues.ShouldContain(i => i.Field == "objectType" && i.Code == "extension");

    [Fact]
    public void ZpExtension_WithSchedule_IsValid() =>
        Check(BasCodecTests.Example() with { Erweiterung = "ZP", ObjectType = "SCH", ObjectTemplate = null }).HasErrors.ShouldBeFalse();

    [Fact]
    public void Template_MustMatchTheObjectType() =>
        Single(Check(BasCodecTests.Example() with { Erweiterung = null, ObjectType = "BI", ObjectTemplate = "AI_MW_T_AMEV1" }), "objectTemplate").Code.ShouldBe("objectType");
}
