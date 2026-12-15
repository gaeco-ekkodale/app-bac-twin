// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

// Generates _docker/gaeco/mont-bactwin.guideline (SchemaVersion 3.0) with the classification mont:BACtwinDataPoint.
// Usage: MontBactwinGuideline [catalog.json] [out.guideline]
// Input is ontology/bactwin-catalog.json (tools/BactwinCatalog/extract_bactwin_catalog.py, from the AMEV
// BACtwin libraries). Identifiers are fixed so a re-generated file upserts the same guideline in the
// GuidelineService. Pattern: AASX tools/MontAasGuideline.
using System.Text.Json;
using Guideline.Model.Enums;
using Guideline.Model.Model;
using GuidelineModelIO;

var catalogPath = args.Length > 0 ? args[0] : Path.Combine("..", "..", "ontology", "bactwin-catalog.json");
var output = args.Length > 1 ? args[1] : Path.Combine("..", "..", "_docker", "gaeco", "mont-bactwin.guideline");

using var catalog = JsonDocument.Parse(File.ReadAllText(catalogPath));
var root = catalog.RootElement;
var cls = root.GetProperty("classification");
var source = root.GetProperty("source");

var guideline = new Guideline.Model.Model.Guideline
{
    SchemaVersion = Guideline.Model.Model.Guideline.CurrentSchemaVersion,
    Identifier = "6969e8fb-67eb-4ad1-bced-28f810943b69",
    ID = "06ae6a60-b650-4dec-842b-d6f735f056bd",
    Name = "mont - BACtwin extension",
    Description = $"BACtwin data point link data (BACtwin app). Enums from {source.GetProperty("title").GetString()} " +
                  $"({source.GetProperty("version").GetString()}, {source.GetProperty("date").GetString()}).",
    Version = "1.0",
};
guideline.ComplexData.Identifier = StableGuid("complexdata");
guideline.ComplexData.ID = StableGuid("complexdata-id");
guideline.Domain.Identifier = "ea10b685-8f4d-4982-948a-eade11552059";
guideline.Domain.ID = guideline.Domain.Identifier;
guideline.Domain.Name = "mont BACtwin";
guideline.Domain.Version = "1.0";

var propertySet = new PropertySet
{
    Identifier = "8ea003bf-4198-4594-85d7-cd48513a4aba",
    ID = "8ea003bf-4198-4594-85d7-cd48513a4aba",
    Name = "BACtwin",
};
guideline.Domain.PropertySets.Add(propertySet);

var classification = new Classification
{
    Identifier = cls.GetProperty("iri").GetString()!,
    ID = cls.GetProperty("iri").GetString()!,
    Code = cls.GetProperty("code").GetString()!,
    Name = cls.GetProperty("name").GetString()!,
    Definition = "BACnet object addressed by an AMEV BACtwin user addressing key (BAS), CRMdig D1 Digital Object, subclass of mont:DigitalResource.",
    Description = "One BACnet object (data point), linked to an IFC element or space via mont:isAbout. Holds BAS parts and BACnet address only, no values.",
    Version = "1.0",
};
// Parent stays empty: a parent can only be referenced inside the same guideline file;
// mont:DigitalResource lives in mont.guideline. The subclass edge is in mont-bactwin.ttl.

var sort = 0;
foreach (var p in root.GetProperty("properties").EnumerateArray())
{
    var id = p.GetProperty("iri").GetString()!;
    var name = p.GetProperty("name").GetString()!;
    var description = p.GetProperty("description").GetString()!;
    var type = p.GetProperty("type").GetString();

    Property property;
    PropertyAssignment assignment;
    switch (type)
    {
        case "enum":
            // One item whose Values map the stored value (the abbreviation as it stands in the BAS) to
            // its label, like IBPDI and the IFC supplements: the InstanceService offers every
            // key/value pair of every item as a choice (GetClassificationConsumer). AMEV metadata
            // (UUID, status, listed positions) stays in bactwin-catalog.json, which the app embeds.
            var enumProperty = new PropertyEnum { StorageType = StorageType.String };
            var item = new PropertyEnumItem { ID = StableGuid($"enum|{id}"), Name = name };
            foreach (var it in p.GetProperty("items").EnumerateArray())
            {
                var code = it.GetProperty("name").GetString()!;
                var values = it.GetProperty("values");
                var label = values.TryGetProperty("de", out var de) && de.GetString() is { Length: > 0 } text
                    ? $"{code} - {text}"
                    : code;
                if (values.TryGetProperty("status", out var status) && status.GetString() is { Length: > 0 } s)
                    label += $" ({s})";
                item.Values[code] = label;
            }
            enumProperty.Enums.Add(item);
            property = enumProperty;
            // FreeTextEnabled = false: only values of the AMEV catalog. New abbreviations come with a
            // new catalog version (AMEV 4.11), not as free text.
            assignment = new PropertyEnumAssignment { Property = enumProperty, FreeTextEnabled = false };
            break;
        case "integer":
            var min = p.GetProperty("min").GetString();
            var max = p.GetProperty("max").GetString();
            var intProperty = new PropertySimple
            {
                StorageType = StorageType.Integer,
                Min = min, MinIsInclusive = true,
                Max = max, MaxIsInclusive = true,
            };
            property = intProperty;
            assignment = new PropertySimpleAssignment
            {
                Property = intProperty,
                Min = min, MinIsInclusive = true,
                Max = max, MaxIsInclusive = true,
            };
            break;
        default:
            var stringProperty = new PropertySimple { StorageType = StorageType.String };
            property = stringProperty;
            assignment = new PropertySimpleAssignment { Property = stringProperty };
            break;
    }

    property.Identifier = id;
    property.ID = id;
    property.Code = name;
    property.Name = name;
    property.Description = description;
    property.Definition = description;
    assignment.ID = StableGuid("assignment|" + id);
    guideline.Domain.Properties.Add(property);

    classification.ClassificationProperties.Add(new ClassificationProperty
    {
        // Same identifier as the property (like mont.guideline / mont-aas.guideline):
        // graph events key node properties by this identifier.
        Identifier = id,
        ID = id,
        IsRequired = p.GetProperty("required").GetBoolean(),
        PropertyAssignment = assignment,
        PropertySet = propertySet,
        SortNumber = sort++,
    });
}
guideline.Domain.Classifications.Add(classification);

var readerWriter = new GuidelineReaderWriter();
readerWriter.GuidelineWrite(guideline, output);

// Round trip: the reader the services use must accept the result.
var check = readerWriter.GuidelineRead(output);
var c = check.Domain.Classifications.Single();
Console.WriteLine($"Wrote {Path.GetFullPath(output)}: SchemaVersion {check.SchemaVersion}, {c.Identifier}, {c.ClassificationProperties.Count} properties");
foreach (var cp in c.ClassificationProperties)
{
    var prop = cp.PropertyAssignment.Property;
    var detail = prop is PropertyEnum pe ? $"enum {pe.Enums.Sum(e => e.Values.Count)}" : prop.StorageType.ToString();
    Console.WriteLine($"  {cp.Identifier,-75} {detail}{(cp.IsRequired ? ", required" : "")}");
}
return 0;

// Deterministic GUID (MD5 of a name) so that every run writes the same file.
static string StableGuid(string name) =>
    new Guid(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes("mont-bactwin|" + name))).ToString();
