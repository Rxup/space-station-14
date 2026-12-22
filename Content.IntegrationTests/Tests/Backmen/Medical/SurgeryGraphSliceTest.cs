using System.Linq;
using System.Reflection;
using Content.IntegrationTests.Fixtures;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Graph;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

[TestFixture]
public sealed class SurgeryGraphSliceTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task FirstSlice_GeneratesGuideAndWoundsChest()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);

            Assert.That(entMan.HasComponent<SurgeryGuideTargetComponent>(human), Is.False,
                "The alternate offmed guide must not be exposed; surgery goes through SurgeryBui only.");
            Assert.That(entMan.HasComponent<ConstructionComponent>(human), Is.False,
                "A SurgeryGraph must not be attached to mobs while the Backmen panel is the only entry point.");

            var protoMan = Server.ProtoMan;
            Assert.That(protoMan.TryIndex<ConstructionPrototype>("SurgeryGuideOpenIncision", out var openIncision), Is.True);
            Assert.That(openIncision!.Type, Is.EqualTo(ConstructionType.NodeToNode));
            Assert.That(openIncision.Category, Is.EqualTo("Surgery"));
            var getGuide = typeof(ConstructionSystem).GetMethod("GetGuide", BindingFlags.Instance | BindingFlags.NonPublic);
            var guide = (ConstructionGuide?) getGuide!.Invoke(entMan.System<ConstructionSystem>(), new object[] { openIncision });
            Assert.That(guide, Is.Not.Null, "A tool-first NodeToNode guide must be generated on the server.");
            Assert.That(guide!.Entries.Length, Is.GreaterThan(0));
            Assert.That(
                guide.Entries.Where(entry => entry.EntryNumber != null).Select(entry => entry.EntryNumber),
                Is.EqualTo(new int?[] { 1 }),
                "The NodeToNode guide header must not duplicate the number of its first real step.");

            Assert.That(protoMan.TryIndex<ConstructionGraphPrototype>("SurgeryGraph", out var graph), Is.True);
            var openingEdge = graph!.Edge("Base", "OpenIncision");
            Assert.That(openingEdge, Is.Not.Null);
            Assert.That(openingEdge!.Completed, Has.Count.EqualTo(1));
            Assert.That(openingEdge.Completed[0], Is.TypeOf<AddWound>());
            var openingWound = (AddWound) openingEdge.Completed[0];
            Assert.That(openingWound.Wound, Is.EqualTo("Slash"));
            Assert.That(openingWound.Part, Is.EqualTo(BodyPartType.Chest));
            Assert.That(openingWound.Damages.GetTotal(), Is.EqualTo(FixedPoint2.New(10)));

            var scalpel = entMan.SpawnAtPosition("Scalpel", map.GridCoords);
            Assert.That(entMan.HasComponent<SurgeryGuideToolComponent>(scalpel), Is.True);
            Assert.That(entMan.System<SharedToolSystem>().HasQuality(scalpel, "Incising"), Is.True);

            var body = entMan.System<BkmBodySharedSystem>();
            Assert.That(body.TryGetWoundableTargetByType(human, BodyPartType.Chest, null, out var chest), Is.True);
            var wounds = entMan.System<WoundSystem>();
            var before = wounds.GetWoundableWounds(chest).Count();

            openingWound.PerformAction(human, null, entMan);

            Assert.That(wounds.GetWoundableWounds(chest).Count(), Is.GreaterThan(before),
                "The graph AddWound adapter must create a Backmen wound on the selected woundable.");
        });
    }

    [Test]
    public async Task OrganGraphActions_UseRemainingIntegrity()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            Assert.That(entMan.System<BodySystem>().TryGetOrganByCategory(human, "Heart", out var heart), Is.True);

            new ChangeOrganDamage { Category = "Heart", Amount = FixedPoint2.New(5) }
                .PerformAction(human, null, entMan);

            var organ = entMan.GetComponent<OrganComponent>(heart);
            Assert.That(organ.OrganIntegrity, Is.EqualTo(organ.IntegrityCap - FixedPoint2.New(5)));
            Assert.That(organ.OrganSeverity, Is.EqualTo(OrganSeverity.Damaged));
            Assert.That(new OrganDamage { Category = "Heart", Min = 5, Max = 5 }.Condition(human, entMan), Is.True);
        });
    }
}
