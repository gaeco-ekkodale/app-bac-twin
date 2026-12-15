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
using Gaeco.BacTwin.Domain.Models;
using Gaeco.Graph.Contracts;

namespace Gaeco.BacTwin.Api.Tests.Unit;

/// <summary>T3 (idempotent upsert, no duplicates) and T5 (no event for another node) of UC-6 10.2.</summary>
public class DataPointPlannerTests
{
    private static readonly Guid UseCase = Guid.Parse("413e3104-521f-4326-b138-398d2c77cb0c");
    private static readonly Guid Room = Guid.Parse("0f3c2b1a-0000-4000-8000-000000000001");

    private static (Guid NodeId, Dictionary<string, string?> Desired) Desired(DataPointInput input)
    {
        var bas = BasCodec.Compose(input, OperatorSpecification.AmevExample(), BactwinCatalog.Default);
        return (BactwinVocabulary.NodeId(bas.Bas), input.ToProperties(bas.OrtsBas, bas.Bas, "BACtwin 2026 AMEV1.2"));
    }

    /// <summary>The node of a node event, the subject of a relation event.</summary>
    private static string Id(InboxEvent e) => e switch
    {
        NodeEvent node => node.NodeId,
        RelationEvent relation => relation.Subject,
        _ => string.Empty,
    };

    private static Dictionary<string, string> Stored(Dictionary<string, string?> desired) =>
        desired.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value!);

    [Fact]
    public void NewDataPoint_SendsNodeThenLink()
    {
        var (id, desired) = Desired(BasCodecTests.Example());

        var plan = DataPointPlanner.Plan(new SaveInput(UseCase, Room, id, desired, null, false, null, []));

        plan.Status.ShouldBe(SaveStatus.Created);
        plan.Events.Select(GraphEventTypes.Of).ShouldBe([GraphEventTypes.NodeUpserted, GraphEventTypes.RelationUpserted]);
        plan.Events.ShouldAllBe(e => e.UseCaseId == UseCase);
        var node = (NodeUpserted)plan.Events[0];
        node.Classification.ShouldBe(BactwinVocabulary.DataPoint);
        node.Values!.Values.ShouldNotContain((string?)null); // a new node gets only the values that are set
        node.Values[BactwinVocabulary.Name].ShouldBe(node.Values[BactwinVocabulary.Bas]);
        var link = (RelationUpserted)plan.Events[1];
        (link.Subject, link.Predicate, link.Object).ShouldBe((id.ToString(), BactwinVocabulary.IsAbout, Room.ToString()));
    }

    [Fact]
    public void SavingAgainUnchanged_SendsNothing()
    {
        var (id, desired) = Desired(BasCodecTests.Example());

        var plan = DataPointPlanner.Plan(new SaveInput(UseCase, Room, id, desired, Stored(desired), true, id, []));

        plan.Status.ShouldBe(SaveStatus.Unchanged);
        plan.Events.ShouldBeEmpty();
    }

    [Fact]
    public void ChangedValue_SendsOnlyThatValue_RemovedValueAsNull()
    {
        var (id, before) = Desired(BasCodecTests.Example() with { Description = "alt" });
        var (_, after) = Desired(BasCodecTests.Example() with { ObjectInstance = 18, Description = null });

        var plan = DataPointPlanner.Plan(new SaveInput(UseCase, Room, id, after, Stored(before), true, id, []));

        plan.Status.ShouldBe(SaveStatus.Updated);
        var node = (NodeUpserted)plan.Events.ShouldHaveSingleItem();
        node.Values.ShouldBe(new Dictionary<string, string?>
        {
            [BactwinVocabulary.ObjectInstance] = "18",
            [BactwinVocabulary.Description] = null,
        });
    }

    [Fact]
    public void ChangedBas_CreatesTheNewNodeAndRemovesTheOld()
    {
        var (oldId, _) = Desired(BasCodecTests.Example());
        var (newId, desired) = Desired(BasCodecTests.Example() with { FunktionNr = 2 });
        var oldEdge = new GraphEdge { SubjectId = oldId, PropertyUri = BactwinVocabulary.IsAbout, ObjectId = Room };

        var plan = DataPointPlanner.Plan(new SaveInput(UseCase, Room, newId, desired, null, false, oldId, [oldEdge]));

        plan.Status.ShouldBe(SaveStatus.Replaced);
        plan.Events.Select(e => (GraphEventTypes.Of(e), Id(e))).ShouldBe(
        [
            (GraphEventTypes.NodeUpserted, newId.ToString()),
            (GraphEventTypes.RelationUpserted, newId.ToString()),
            (GraphEventTypes.RelationDeleted, oldId.ToString()),
            (GraphEventTypes.NodeDeleted, oldId.ToString()),
        ]);
    }

    [Fact]
    public void NoEventEverWritesTheBuildingObject()
    {
        var (oldId, _) = Desired(BasCodecTests.Example());
        var (newId, desired) = Desired(BasCodecTests.Example() with { FunktionNr = 2 });
        var plans = new[]
        {
            DataPointPlanner.Plan(new SaveInput(UseCase, Room, newId, desired, null, false, null, [])),
            DataPointPlanner.Plan(new SaveInput(UseCase, Room, newId, desired, null, false, oldId,
                [new GraphEdge { SubjectId = oldId, PropertyUri = BactwinVocabulary.IsAbout, ObjectId = Room }])),
        };

        foreach (var e in plans.SelectMany(p => p.Events))
        {
            if (e is NodeUpserted node)
                node.Classification.ShouldBe(BactwinVocabulary.DataPoint);
            if (e is NodeDeleted deleted)
                deleted.NodeId.ShouldNotBe(Room.ToString());
        }
    }

    [Fact]
    public void ElementGone_RemovesLinkAndDataPoint_OthersUntouched()
    {
        var door = Guid.NewGuid();
        var dp1 = Guid.NewGuid();
        var dp2 = Guid.NewGuid();
        var otherRoomPoint = Guid.NewGuid();
        GraphEdge Link(Guid s, Guid o) => new() { SubjectId = s, PropertyUri = BactwinVocabulary.IsAbout, ObjectId = o };

        var events = LinkRemovalPlanner.Plan(UseCase, door, [Link(dp1, door), Link(dp2, door), Link(otherRoomPoint, Room)]);

        events.Select(e => (GraphEventTypes.Of(e), Id(e))).ShouldBe(
        [
            (GraphEventTypes.RelationDeleted, dp1.ToString()),
            (GraphEventTypes.RelationDeleted, dp2.ToString()),
            (GraphEventTypes.NodeDeleted, dp1.ToString()),
            (GraphEventTypes.NodeDeleted, dp2.ToString()),
        ]);
    }

    [Fact]
    public void FormValues_RoundTripThroughTheNodeProperties()
    {
        var input = BasCodecTests.Example() with { Description = "Präsenz Raum 1", Endpoint = "bacnet://4381001" };
        var (_, desired) = Desired(input);

        var back = DataPointInput.FromProperties(Stored(desired), OperatorSpecification.AmevExample());

        back.OrtsBlocks.ShouldBe(input.OrtsBlocks);
        (back with { OrtsBlocks = input.OrtsBlocks }).ShouldBe(input);
    }
}
