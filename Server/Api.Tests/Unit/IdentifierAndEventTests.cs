// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text;
using Gaeco.BacTwin.Domain.Bactwin;
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.Graph.Contracts;

namespace Gaeco.BacTwin.Api.Tests.Unit;

public class IdentifierAndEventTests
{
    [Fact]
    public void UuidV5_MatchesRfcReferenceVector() =>
        // Python: uuid.uuid5(uuid.NAMESPACE_DNS, "python.org")
        Uuid.V5(Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8"), "python.org")
            .ShouldBe(Guid.Parse("886313e1-3b8a-5372-9b90-0c9aee199e5d"));

    [Fact]
    public void DataPointNodeId_IsUuidV5OverTheBas_Stable()
    {
        const string bas = "ABF438_04yyzz_R0001_480_RAR04°01_#####_RU~_RBG01_T~~01_MW~01";
        BactwinVocabulary.NodeId(bas).ShouldBe(Uuid.V5(BactwinVocabulary.NodeIdNamespace, bas));
        BactwinVocabulary.NodeId(bas).ShouldBe(BactwinVocabulary.NodeId(bas));
        BactwinVocabulary.NodeId(bas).ShouldNotBe(BactwinVocabulary.NodeId(bas + "_TL"));
    }

    [Fact]
    public void NodeUpserted_IsWrittenPascalCase_WithNullForAnEmptyField()
    {
        var useCase = Guid.Parse("413e3104-521f-4326-b138-398d2c77cb0c");
        var id = Guid.NewGuid();
        var body = new NodeUpserted
        {
            UseCaseId = useCase,
            NodeId = id.ToString(),
            Classification = BactwinVocabulary.DataPoint,
            Values = new Dictionary<string, string?> { [BactwinVocabulary.Bas] = "h", [BactwinVocabulary.Description] = null },
        };

        var json = Encoding.UTF8.GetString(GraphJson.SerializeToUtf8Bytes(body));

        json.ShouldContain($"\"UseCaseId\":\"{useCase}\"");
        json.ShouldContain($"\"NodeId\":\"{id}\"");
        json.ShouldContain($"\"{BactwinVocabulary.Description}\":null");
        json.ShouldNotContain("BatchId");
    }

    [Fact]
    public void Link_IsAboutFromTheDataPointToItsPlace()
    {
        var useCase = Guid.NewGuid();
        var dataPoint = Guid.NewGuid();
        var place = Guid.NewGuid();

        var link = LinkEvents.Upserted(useCase, dataPoint, place);

        (link.UseCaseId, link.Subject, link.Predicate, link.Object).ShouldBe((useCase, dataPoint.ToString(), BactwinVocabulary.IsAbout, place.ToString()));
        LinkEvents.Deleted(useCase, dataPoint, place).Subject.ShouldBe(dataPoint.ToString());
    }

    [Theory]
    [InlineData("https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/class/IfcDoor", "IfcDoor")]
    [InlineData("https://gaeco.ekkodale.com/ontology/mont#BACtwinDataPoint", "BACtwinDataPoint")]
    public void LocalName_TakesTheLastSegment(string iri, string expected) =>
        NodeValues.LocalName(iri).ShouldBe(expected);

    [Fact]
    public void NodeValues_ReadNameAndGlobalId_ButNotMontIfcGlobalId()
    {
        var properties = new Dictionary<string, string>
        {
            ["https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/prop/Name"] = " Tür 1 ",
            ["https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/prop/GlobalId"] = "013Hjg3znA3ePmEwB5u$35",
        };
        NodeValues.Name(properties).ShouldBe("Tür 1");
        NodeValues.IfcGlobalId(properties).ShouldBe("013Hjg3znA3ePmEwB5u$35");
        NodeValues.Name(new Dictionary<string, string> { [BactwinVocabulary.Name] = "BAS" }).ShouldBe("BAS");
    }
}
