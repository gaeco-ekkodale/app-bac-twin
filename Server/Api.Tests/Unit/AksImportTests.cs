// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Api.Import;
using Gaeco.BacTwin.Domain.Bactwin;
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.BacTwin.Domain.Import;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Gaeco.BacTwin.Api.Tests.Unit;

/// <summary>Mass import of an AKS list (EPLAN export): columns, mapping of a row, places, reading the .xlsx.</summary>
public class AksImportTests
{
    private static readonly BactwinCatalog Catalog = BactwinCatalog.Default;
    private static readonly GraphVocabulary Vocabulary = new();

    // Header row of the EPLAN export V01 (shortened), with the blanks and typos of the original.
    private static readonly string[] Headers =
    [
        "Level1_Liegenschaft_Bezeichnung", "Level2_Gebäude_Beschreibung", "Level2_Gebäude_Bezeichnung",
        "Level3_Automationsschwerpunkt_Bezeichnung", "Level4_ Gewerk_Beschreibung", "Level4_Gewerk_Bezeichnung",
        "Level5_Anlage_Bezeichnung", "Level6_Teilanlage_Beschreibung", "Level6_Teilanlage_Bezeichnung",
        "Level8_ Bereich_Beschreibung", "Level8_Bereich_Bezeichnung", "Level10_Baugruppe_Bezeichnung",
        "Level11_MediumPosition_Bezeichnung", "Level12_Aggregat_Bezeichnung", "Level13_Betriebsmittel_Bezeichnung",
        "Level14_BM-Funktion", "Level15_Erweiterung", "Vollständige Adresse (BAS AMEV BACtwin)",
        "BAC Object Template ID ", "BAC Object Type Short", "BAC Description [28] (konfigurierbar)",
        "BAC Object Identifer [75]", "BAC Description [28]",
    ];

    private static SheetRow Row(int number, params (string Header, string? Value)[] cells)
    {
        var values = Headers.ToDictionary(h => h, _ => (string?)null);
        foreach (var (header, value) in cells)
            values[header] = value;
        return new SheetRow(number, values);
    }

    private static SheetRow Pump(int number = 2) => Row(number,
        ("Level2_Gebäude_Bezeichnung", "ASP01"), ("Level3_Automationsschwerpunkt_Bezeichnung", "410"),
        ("Level4_Gewerk_Bezeichnung", "ENT01"), ("Level5_Anlage_Bezeichnung", "##"),
        ("Level6_Teilanlage_Bezeichnung", "U02"), ("Level6_Teilanlage_Beschreibung", "2. Untergeschoss"),
        ("Level8_Bereich_Bezeichnung", "U02-00-001"), ("Level8_ Bereich_Beschreibung", "Technik"),
        ("Level10_Baugruppe_Bezeichnung", "HBA01"), ("Level11_MediumPosition_Bezeichnung", "AW~"),
        ("Level12_Aggregat_Bezeichnung", "PPE01"), ("Level13_Betriebsmittel_Bezeichnung", "#####"),
        ("Level14_BM-Funktion", "SM~01"), ("Vollständige Adresse (BAS AMEV BACtwin)", "ASP01_410_ENT01_##_U02_HBA01_AW~_PPE01_#####_SM~01_"),
        ("BAC Object Template ID ", "BI_SM_AMEV1"), ("BAC Object Type Short", "BI"),
        ("BAC Description [28] (konfigurierbar)", "Pumpe Hebeanlage Störmeldung"), ("BAC Description [28]", "Störmeldung"));

    [Fact]
    public void Columns_are_found_despite_blanks_case_and_typos()
    {
        var columns = AksColumns.Resolve(Headers);

        columns.Missing.ShouldBeEmpty();
        columns.Code(AksColumns.AnlageLevel).ShouldBe("Level4_Gewerk_Bezeichnung");
        columns.DescriptionOf(AksColumns.RoomLevel).ShouldBe("Level8_ Bereich_Beschreibung");
        columns.Code(AksColumns.FunktionLevel).ShouldBe("Level14_BM-Funktion");
        columns.ObjectTemplate.ShouldBe("BAC Object Template ID ");
        columns.Description.ShouldBe("BAC Description [28] (konfigurierbar)");
        columns.ObjectIdentifier.ShouldBe("BAC Object Identifer [75]");
    }

    [Fact]
    public void A_sheet_without_the_AKS_levels_is_rejected()
    {
        AksColumns.Resolve(["Name", "Wert"]).Missing.Count.ShouldBe(4);
    }

    [Fact]
    public void A_row_becomes_the_BACtwin_blocks_and_the_BACnet_object()
    {
        var row = AksMapper.Map(Pump(), AksColumns.Resolve(Headers), Catalog);

        row.InformationSource.ShouldBe("ASP01");
        row.Place.ShouldBe(new AksPlace("U02", "2. Untergeschoss", "U02-00-001", "Technik"));
        row.SourceBas.ShouldBe("ASP01_410_ENT01_##_U02_HBA01_AW~_PPE01_#####_SM~01");
        row.Notes.ShouldBeEmpty();
        var i = row.Input;
        (i.Gewerk, i.Anlage, i.AnlageNr, i.TeilanlageNr).ShouldBe(("410", "ENT", 1, 0));
        (i.Baugruppe, i.BaugruppeNr, i.Medium, i.Position).ShouldBe(("HBA", 1, "AW", null));
        (i.Aggregat, i.AggregatNr, i.Betriebsmittel, i.BetriebsmittelNr).ShouldBe(("PPE", 1, null, null));
        (i.Funktion, i.FunktionNr, i.Erweiterung).ShouldBe(("SM~", 1, null));
        (i.ObjectType, i.ObjectTemplate, i.ObjectInstance).ShouldBe(("BI", "BI_SM_AMEV1", null));
        i.Description.ShouldBe("Pumpe Hebeanlage Störmeldung");
    }

    [Fact]
    public void Sub_plant_position_extension_and_object_identifier_are_read()
    {
        var row = AksMapper.Map(Row(3,
            ("Level3_Automationsschwerpunkt_Bezeichnung", "420"), ("Level4_Gewerk_Bezeichnung", "VTA01"),
            ("Level5_Anlage_Bezeichnung", "##01"), ("Level10_Baugruppe_Bezeichnung", "HZK02"),
            ("Level11_MediumPosition_Bezeichnung", "HZV"), ("Level12_Aggregat_Bezeichnung", "EF~03"),
            ("Level13_Betriebsmittel_Bezeichnung", "T~~01"), ("Level14_BM-Funktion", "MW~01"),
            ("Level15_Erweiterung", "TL"), ("BAC Object Type Short", "TL"), ("BAC Object Identifer [75]", "TL:17")),
            AksColumns.Resolve(Headers), Catalog);

        var i = row.Input;
        i.TeilanlageNr.ShouldBe(1);
        (i.Medium, i.Position).ShouldBe(("HZ", "V"));
        (i.Betriebsmittel, i.BetriebsmittelNr, i.Erweiterung).ShouldBe(("T~~", 1, "TL"));
        i.ObjectInstance.ShouldBe(17);
        row.Place.ShouldBe(new AksPlace(null, null, null, null));
    }

    [Fact]
    public void A_code_without_number_gets_01_and_a_warning()
    {
        var row = AksMapper.Map(Row(4,
            ("Level3_Automationsschwerpunkt_Bezeichnung", "410"), ("Level4_Gewerk_Bezeichnung", "ENT01"),
            ("Level13_Betriebsmittel_Bezeichnung", "GS~"), ("Level14_BM-Funktion", "SV~01"), ("BAC Object Type Short", "SV")),
            AksColumns.Resolve(Headers), Catalog);

        (row.Input.Betriebsmittel, row.Input.BetriebsmittelNr).ShouldBe(("GS~", 1));
        row.Notes.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            n => n.Field.ShouldBe("betriebsmittelNr"),
            n => n.Severity.ShouldBe(IssueSeverity.Warning));
    }

    [Theory]
    [InlineData("#####", null)]
    [InlineData("###-##-###", null)]
    [InlineData(" ASP01 ", "ASP01")]
    public void Placeholders_are_empty(string text, string? expected) => AksMapper.Value(text).ShouldBe(expected);

    [Theory]
    [InlineData("U02", -2)]
    [InlineData("2.UG", -2)]
    [InlineData("Ebene -3", -3)]
    [InlineData("EG", 0)]
    [InlineData("Ebene 2", 2)]
    [InlineData("6.OG", 6)]
    [InlineData("OG 3", 3)]
    [InlineData("Dach", null)]
    public void Storey_levels(string name, int? level) => PlaceMatcher.Level(name).ShouldBe(level);

    [Theory]
    [InlineData("U02", "U02-00-001", OrtsSource.StoreySpace, "U20001")]
    [InlineData("6.OG", null, OrtsSource.StoreySpace, "06")]
    [InlineData("U01", "U2-00-004", OrtsSource.Space, "0004")]
    [InlineData("EG", null, OrtsSource.Storey, "00")]
    [InlineData(null, null, OrtsSource.StoreySpace, null)]
    [InlineData("U02", null, OrtsSource.BuildingCode, null)]
    public void Location_blocks_from_the_list(string? storey, string? room, OrtsSource source, string? expected) =>
        AksMapper.PlaceCode(new AksPlace(storey, null, room, null), source).ShouldBe(expected);

    private static BuildingTree Tree()
    {
        static TreeSpace Space(string name) => new(Guid.NewGuid(), name, null, [], []);
        var basement = new TreeStorey(Guid.NewGuid(), "Ebene -2", null, [], [Space("U02-00-001")], []);
        var ground = new TreeStorey(Guid.NewGuid(), "Level 0", null, [], [Space("1"), Space("2")], []);
        return new BuildingTree(Guid.NewGuid(), "Musterhaus", "https://ibpdi.org/ontology/2.0/Building", [],
            [new TreeModel(Guid.NewGuid(), "Musterhaus IFC", null, [])], [basement, ground]);
    }

    [Fact]
    public void Places_resolve_to_space_then_storey_then_building()
    {
        var tree = Tree();

        var room = PlaceMatcher.Resolve(new AksPlace("U02", null, "u02 00 001", null), tree, Vocabulary);
        room.Match.ShouldBe(PlaceMatch.Space);
        room.Target!.Id.ShouldBe(tree.Storeys[0].Spaces[0].Id);
        room.Target.StoreyName.ShouldBe("Ebene -2");

        var storey = PlaceMatcher.Resolve(new AksPlace("U02", null, "U02-00-999", null), tree, Vocabulary);
        storey.Match.ShouldBe(PlaceMatch.Storey);
        storey.Target!.Id.ShouldBe(tree.Storeys[0].Id);

        var building = PlaceMatcher.Resolve(new AksPlace("6.OG", null, null, null), tree, Vocabulary);
        building.Match.ShouldBe(PlaceMatch.Building);
        building.Target!.Id.ShouldBe(tree.IfcBuildings[0].Id);

        PlaceMatcher.Targets(tree, Vocabulary).Count.ShouldBe(1 + 2 + 3);
    }

    [Fact]
    public void The_first_worksheet_is_read_with_shared_and_inline_strings()
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();
            var strings = workbook.AddNewPart<SharedStringTablePart>();
            strings.SharedStringTable = new SharedStringTable(new SharedStringItem(new Text("Level3_X_Bezeichnung")), new SharedStringItem(new Text("ENT01")));
            var part = workbook.AddNewPart<WorksheetPart>();
            static Cell Shared(string reference, int index) => new() { CellReference = reference, DataType = CellValues.SharedString, CellValue = new CellValue(index) };
            static Cell Inline(string reference, string text) => new() { CellReference = reference, DataType = CellValues.InlineString, InlineString = new InlineString(new Text(text)) };
            part.Worksheet = new Worksheet(new SheetData(
                new Row(Shared("A1", 0), Inline("C1", "Level4_Y_Bezeichnung")) { RowIndex = 1 },
                new Row(new Cell { CellReference = "A2", CellValue = new CellValue("410") }, Shared("C2", 1)) { RowIndex = 2 },
                new Row(Inline("A3", " ")) { RowIndex = 3 },
                new Row(Inline("C5", "VTA01")) { RowIndex = 5 }));
            workbook.Workbook.AppendChild(new Sheets(new Sheet { Id = workbook.GetIdOfPart(part), SheetId = 1, Name = "EPLAN_Export_V01" }));
        }

        stream.Position = 0;
        var sheet = XlsxSheetReader.Read(stream);

        sheet.Name.ShouldBe("EPLAN_Export_V01");
        sheet.Headers.ShouldBe(["Level3_X_Bezeichnung", "Level4_Y_Bezeichnung"]);
        sheet.Rows.Select(r => r.Number).ShouldBe([2, 5]);
        sheet.Rows[0].Cells["Level3_X_Bezeichnung"].ShouldBe("410");
        sheet.Rows[0].Cells["Level4_Y_Bezeichnung"].ShouldBe("ENT01");
        sheet.Rows[1].Cells["Level4_Y_Bezeichnung"].ShouldBe("VTA01");
    }

    private static MemoryStream Workbook(params string[] cells)
    {
        var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();
            var part = workbook.AddNewPart<WorksheetPart>();
            part.Worksheet = new Worksheet(new SheetData(cells.Select((text, i) => new Row(new Cell
            {
                CellReference = $"A{i + 1}", DataType = CellValues.InlineString, InlineString = new InlineString(new Text(text)),
            }) { RowIndex = (uint)(i + 1) })));
            workbook.Workbook.AppendChild(new Sheets(new Sheet { Id = workbook.GetIdOfPart(part), SheetId = 1, Name = "S" }));
        }

        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void A_list_with_more_rows_than_one_import_takes_is_rejected()
    {
        using var stream = Workbook("Level3_X_Bezeichnung", "410", "420", "430");

        Should.Throw<InvalidDataException>(() => XlsxSheetReader.Read(stream, maxRows: 2)).Message.ShouldContain("höchstens 2");
    }

    [Fact]
    public void A_part_that_unpacks_beyond_the_limit_is_not_read()
    {
        // A zip bomb: little on disk, much XML once unpacked.
        using var stream = Workbook("Level3_X_Bezeichnung", new string('A', 100_000));

        Should.Throw<System.Xml.XmlException>(() => XlsxSheetReader.Read(stream, maxCharactersInPart: 10_000));
    }

    /// <summary>The real export, when given (not in the repository): AKS_XLSX=path dotnet test.</summary>
    [Fact]
    public void The_real_export_maps_every_row()
    {
        var path = Environment.GetEnvironmentVariable("AKS_XLSX");
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return;

        using var stream = File.OpenRead(path);
        var sheet = XlsxSheetReader.Read(stream);
        var columns = AksColumns.Resolve(sheet.Headers);
        columns.Missing.ShouldBeEmpty();
        var rows = sheet.Rows.Select(r => AksMapper.Map(r, columns, Catalog)).ToList();
        rows.Count.ShouldBeGreaterThan(0);
        rows.ShouldAllBe(r => r.Input.Gewerk != null && r.Input.Funktion != null);
    }
}
