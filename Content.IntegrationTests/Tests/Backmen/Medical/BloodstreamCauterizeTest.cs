using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// Heat/cold cauterization must find the body owner through the nubody organ, not only legacy body parts.
/// </summary>
[TestFixture]
public sealed class BloodstreamCauterizeTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task HeatWound_CauterizesBleedingOnNubodyChest()
    {
        await OverrideCVar(Side.Server, CCVars.ArteryHitChance, 0f);
        await OverrideCVar(Side.Server, CCVars.VeinHitChance, 0f);

        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var human = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var body = Server.EntMan.System<BkmBodySharedSystem>();
            var wounds = Server.EntMan.System<WoundSystem>();

            Assert.That(body.TryGetWoundableTargetByType(human, BodyPartType.Chest, null, out var chest), Is.True);
            Assert.That(Server.EntMan.TryGetComponent<WoundableComponent>(chest, out var woundable), Is.True);

            Assert.That(wounds.TryInduceWound(chest, "Slash", FixedPoint2.New(20), out _, woundable), Is.True);
            var bleeding = wounds.GetWoundableWoundsWithComp<BleedInflicterComponent>(chest, woundable).ToList();
            Assert.That(bleeding, Is.Not.Empty);

            foreach (var wound in bleeding)
            {
                wound.Comp2.IsBleeding = true;
                wound.Comp2.BleedingAmountRaw = FixedPoint2.New(10);
                wound.Comp2.Scaling = FixedPoint2.New(1);
            }

            Assert.That(wounds.TryInduceWound(chest, "Heat", FixedPoint2.New(10), out _, woundable), Is.True);
            Assert.That(bleeding.Any(wound => wound.Comp2.IsBleeding), Is.False,
                "A heat wound on a nubody Chest must cauterize its Slash bleeding.");
        });
    }
}
