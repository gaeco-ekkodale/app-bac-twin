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
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.BacTwin.Domain.Models;

namespace Gaeco.BacTwin.Api.Tests.Unit;

/// <summary>The structure of the ekkodale HQ model as it arrives on the 2-Building state topic.</summary>
public class BuildingTreeBuilderTests
{
    private const string Ifc = "https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/class/";
    private static readonly GraphVocabulary Vocabulary = new();

    private readonly List<GraphNode> _nodes = [];
    private readonly List<GraphEdge> _edges = [];

    private Guid Node(string classification, string? name)
    {
        var id = Guid.NewGuid();
        _nodes.Add(new GraphNode { Id = id, ClassificationIdentifier = classification, Name = name, IfcGlobalId = name is null ? null : "G-" + name });
        return id;
    }

    private void Edge(Guid subject, string relation, Guid @object) =>
        _edges.Add(new GraphEdge { SubjectId = subject, PropertyUri = relation, ObjectId = @object });

    private (Guid Building, Guid IfcBuilding, Guid Door, Guid DataPoint) Hq()
    {
        var building = Node("https://ibpdi.org/ontology/2.0/Building", "ekkodale Headquarter");
        var project = Node(Ifc + "IfcProject", "2018_01");
        var site = Node(Ifc + "IfcSite", "Default");
        var ifcBuilding = Node(Ifc + "IfcBuilding", "ekkodale Headquarter");
        var storey0 = Node(Ifc + "IfcBuildingStorey", "Ebene 0");
        var storey10 = Node(Ifc + "IfcBuildingStorey", "Ebene 10");
        var storeyMinus = Node(Ifc + "IfcBuildingStorey", "Ebene -1");
        var space2 = Node(Ifc + "IfcSpace", "2");
        var space10 = Node(Ifc + "IfcSpace", "10");
        var door = Node(Ifc + "IfcDoor", "Haustüre");
        var wall = Node(Ifc + "IfcWall", "Wand");
        var opening = Node(Ifc + "IfcOpeningElement", "Öffnung");
        var lamp = Node(Ifc + "IfcLightFixture", "Leuchte");
        var dataPoint = Node(BactwinVocabulary.DataPoint, null);
        var roomPoint = Node(BactwinVocabulary.DataPoint, null);

        Edge(building, "http://gaeco.example.org/links#BuildingHasIfcBuilding", ifcBuilding);
        Edge(project, Vocabulary.AggregatesRelation, site);
        Edge(site, Vocabulary.AggregatesRelation, ifcBuilding);
        foreach (var storey in new[] { storey0, storey10, storeyMinus })
            Edge(ifcBuilding, Vocabulary.AggregatesRelation, storey);
        Edge(storey0, Vocabulary.AggregatesRelation, space10);
        Edge(storey0, Vocabulary.AggregatesRelation, space2);
        Edge(storey0, Vocabulary.ContainsElementRelation, door);
        Edge(storey0, Vocabulary.ContainsElementRelation, wall);
        Edge(storey0, Vocabulary.ContainsElementRelation, opening);
        Edge(space2, Vocabulary.ContainsElementRelation, lamp);
        Edge(wall, "https://gaeco.ekkodale.com/ontology/hasFillingElement", opening);
        Edge(dataPoint, BactwinVocabulary.IsAbout, door);
        Edge(roomPoint, BactwinVocabulary.IsAbout, space2);
        // AASX links with the same predicate: an AAS at the door is no data point.
        Edge(Node("https://gaeco.ekkodale.com/ontology/mont#AASResource", "Türschließer"), BactwinVocabulary.IsAbout, door);
        return (building, ifcBuilding, door, dataPoint);
    }

    [Fact]
    public void Build_FromIbpdiBuilding_FollowsProjectSiteBuildingStoreySpace()
    {
        var (building, ifcBuilding, door, dataPoint) = Hq();

        var tree = BuildingTreeBuilder.Build(new GraphSnapshot(_nodes, _edges), building, Vocabulary)!;

        tree.Name.ShouldBe("ekkodale Headquarter");
        tree.IfcBuildings.Single().Id.ShouldBe(ifcBuilding);
        tree.Storeys.Select(s => s.Name).ShouldBe(["Ebene -1", "Ebene 0", "Ebene 10"]);

        var ground = tree.Storeys[1];
        ground.Spaces.Select(s => s.Name).ShouldBe(["2", "10"]);
        ground.Elements.Select(e => e.Classification).ShouldBe(["IfcDoor", "IfcWall"]); // no opening
        ground.Spaces[0].Elements.Single().Name.ShouldBe("Leuchte");

        var doorElement = ground.Elements.Single(e => e.Id == door);
        doorElement.DataPointIds.ShouldBe([dataPoint]);
        ground.Spaces[0].DataPointIds.Count.ShouldBe(1); // a data point at a room (room automation)
        ground.DataPointIds.ShouldBeEmpty();
        doorElement.IfcGlobalId.ShouldBe("G-Haustüre");

        tree.AllElements().Count().ShouldBe(3);
    }

    [Fact]
    public void Build_FromIfcBuilding_Works()
    {
        var (_, ifcBuilding, _, _) = Hq();

        var tree = BuildingTreeBuilder.Build(new GraphSnapshot(_nodes, _edges), ifcBuilding, Vocabulary)!;

        tree.Storeys.Count.ShouldBe(3);
    }

    [Fact]
    public void Build_BuildingWithoutModel_HasNoStoreys()
    {
        var building = Node("https://ibpdi.org/ontology/2.0/Building", "Rondo");

        var tree = BuildingTreeBuilder.Build(new GraphSnapshot(_nodes, _edges), building, Vocabulary)!;

        tree.IfcBuildings.ShouldBeEmpty();
        tree.Storeys.ShouldBeEmpty();
    }

    [Fact]
    public void Build_UnknownRoot_ReturnsNull() =>
        BuildingTreeBuilder.Build(new GraphSnapshot([], []), Guid.NewGuid(), Vocabulary).ShouldBeNull();

    [Fact]
    public void NaturalComparer_SortsNumbersByValue() =>
        new[] { "Raum 10", "Raum 2", null, "Raum 1" }.Order(NaturalComparer.Instance)
            .ShouldBe(["Raum 1", "Raum 2", "Raum 10", null]);
}
